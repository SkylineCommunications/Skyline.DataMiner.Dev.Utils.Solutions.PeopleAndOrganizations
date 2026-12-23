namespace RT_PeopleAndOrganizations.PeopleOrganization.People
{
	using System;
	using System.Linq;

	using RT_PeopleAndOrganizations.Querying;
	using RT_PeopleAndOrganizations.RegressionTests;

	using Skyline.DataMiner.Net.Messages.SLDataGateway;
	using Skyline.DataMiner.Solutions.PeopleAndOrganizations.API;

	using SLDataGateway.API.Querying;
	using SLDataGateway.API.Types.Querying;

	[TestClass]
	[DoNotParallelize]
	[TestCategory("IntegrationTest")]
	public sealed class SkillFilterTests : IDisposable
	{
		private readonly TestObjectCreator objectCreator;

		private FilterElement<Person> scope = new FALSEFilterElement<Person>();

		public SkillFilterTests()
		{
			objectCreator = new TestObjectCreator(TestContext);
		}

		private static IntegrationTestContext TestContext => TestContextManager.SharedTestContext;

		public void Dispose()
		{
			objectCreator.Dispose();
		}

		[TestMethod]
		public void MatchesExactSkillOnly()
		{
			var people = CreatePeople(["Senior Editor"], ["Camera", "Editor"], ["Editor2"], ["Audio"], []);

			AssertMatches(PersonExposers.Skills.Contains("Editor"), people[1]);
			AssertMatches(PersonExposers.Skills.Contains("editor"));
			AssertMatches(PersonExposers.Skills.Contains("Unknown"));
			AssertMatches(PersonExposers.Skills.NotContains("Editor"), people[0], people[2], people[3], people[4]);
			AssertMatches(new NOTFilterElement<Person>(PersonExposers.Skills.Contains("Editor")), people[0], people[2], people[3], people[4]);
			AssertMatches(new NOTFilterElement<Person>(PersonExposers.Skills.NotContains("Editor")), people[1]);
		}

		[TestMethod]
		public void MatchesSkillAtAnyPosition()
		{
			var people = CreatePeople(["Editor", "Audio", "Camera"], ["Audio", "Editor", "Camera"], ["Audio", "Camera", "Editor"], ["Editor"]);

			AssertMatches(PersonExposers.Skills.Contains("Editor"), people);
		}

		[TestMethod]
		[DataRow("C++", "C")]
		[DataRow("A.B", "AxB")]
		[DataRow("Audio (live)", "Audio live")]
		[DataRow(@"Pro\Tools", "ProTools")]
		public void MatchesSpecialCharactersLiterally(string name, string otherName)
		{
			var people = CreatePeople([name], [otherName]);

			AssertMatches(PersonExposers.Skills.Contains(name), people[0]);
			AssertMatches(PersonExposers.Skills.Contains(otherName), people[1]);
		}

		[TestMethod]
		public void CombinesWithOtherFilters()
		{
			var people = CreatePeople(["Editor"], ["Editor", "Audio"], ["Senior Editor"], ["Audio"]);
			var editor = PersonExposers.Skills.Contains("Editor");
			var audio = PersonExposers.Skills.Contains("Audio");

			AssertMatches(editor.AND(audio), people[1]);
			AssertMatches(editor.OR(audio), people[0], people[1], people[3]);
			AssertMatches(editor.AND(PersonExposers.Skills.NotContains("Audio")), people[0]);
			AssertMatches(editor.AND(PersonExposers.State.UncheckedEqual(PersonState.Draft)), people[0], people[1]);
			AssertMatches(editor.AND(PersonExposers.State.UncheckedEqual(PersonState.Active)));
			AssertMatches(editor.OR(PersonExposers.Name.Equal(people[2].Name)), people[0], people[1], people[2]);
			AssertMatches(new NOTFilterElement<Person>(editor.OR(PersonExposers.Name.Equal(people[2].Name))), people[3]);
			AssertMatches(new NOTFilterElement<Person>(editor.AND(PersonExposers.Name.Equal(people[0].Name))), people[1], people[2], people[3]);
		}

		[TestMethod]
		public void AppliesLimitAndPagingToExactMatches()
		{
			var people = CreatePeople(["Senior Editor"], ["Editor"], ["Editor2"], ["Editor"], ["Editor"]);
			var query = scope.AND(PersonExposers.Skills.Contains("Editor")).ToQuery();
			var ascending = query.OrderBy(PersonExposers.Name, false);
			var descending = query.OrderByDescending(PersonExposers.Name, false);

			QueryAssert.Read(TestContext.Api.People, [people[1]], ascending.WithLimit(LimitBy.Default.WithLimit(1)));
			QueryAssert.Read(TestContext.Api.People, [people[4], people[3]], descending.WithLimit(LimitBy.Default.WithLimit(2)));
			QueryAssert.Count(TestContext.Api.People, [people[1], people[3]], ascending.WithLimit(LimitBy.Default.WithLimit(2)));
			QueryAssert.ReadPaged(TestContext.Api.People, [people[1], people[3]], ascending.WithLimit(LimitBy.Default.WithLimit(2)), 1);

			var pages = TestContext.Api.People.ReadPaged(ascending, 2).ToList();
			CollectionAssert.AreEqual(new[] { 2, 1 }, pages.Select(x => x.Count()).ToArray());
			CollectionAssert.AreEqual(new[] { true, false }, pages.Select(x => x.HasNextPage).ToArray());
		}

		[TestMethod]
		public void DoesNotIncludeSkillsOfTeam()
		{
			var team = objectCreator.CreateTeam(new Team { Name = $"{Guid.NewGuid()}_Team" }.AddSkill(objectCreator.GetOrCreateSkills(["Editor"]).Single()));
			var role = objectCreator.CreateRole(new Role { Name = $"{Guid.NewGuid()}_Role" });
			var person = new Person { Name = $"{Guid.NewGuid()}_Person" };
			person.AddTeamMembership(new TeamMembership(team) { RoleId = role.Id });
			person = objectCreator.CreatePerson(person);
			scope = PersonExposers.Id.Equal(person.Id);

			AssertMatches(PersonExposers.TeamMemberships.TeamId.Contains(team.Id), person);
			AssertMatches(PersonExposers.Skills.Contains("Editor"));
		}

		[TestMethod]
		[DataRow(null)]
		[DataRow("")]
		[DataRow(" ")]
		[DataRow(" Editor")]
		[DataRow("Editor ")]
		[DataRow("Editor,Audio")]
		public void InvalidSkillNameThrows(string name)
		{
			var filter = PersonExposers.Skills.Contains(name);

			Assert.ThrowsException<ArgumentException>(() => TestContext.Api.People.Read(filter));
			Assert.ThrowsException<ArgumentException>(() => TestContext.Api.People.Count(filter));
			Assert.ThrowsException<ArgumentException>(() => TestContext.Api.People.ReadPaged(filter));
		}

		private void AssertMatches(FilterElement<Person> filter, params Person[] expected)
		{
			var scopedFilter = scope.AND(filter);
			var query = scopedFilter.ToQuery().OrderBy(PersonExposers.Name, false);
			var expectedIds = expected.Select(x => x.Id).ToList();

			QueryAssert.Read(TestContext.Api.People, expected, query);
			QueryAssert.Count(TestContext.Api.People, expected, query);
			QueryAssert.ReadPaged(TestContext.Api.People, expected, query, 2);

			CollectionAssert.AreEquivalent(expectedIds, TestContext.Api.People.Read(scopedFilter).Select(x => x.Id).ToList());
			CollectionAssert.AreEquivalent(expectedIds, TestContext.Api.People.ReadPaged(scopedFilter, 2).SelectMany(x => x).Select(x => x.Id).ToList());
			Assert.AreEqual(expected.Length, TestContext.Api.People.Count(scopedFilter));
		}

		private Person[] CreatePeople(params string[][] skillsPerPerson)
		{
			var prefix = Guid.NewGuid();

			var skillsByName = objectCreator.GetOrCreateSkills(skillsPerPerson.SelectMany(x => x)).ToDictionary(x => x.Name);

			var people = skillsPerPerson
				.Select((skills, i) => new Person { Name = $"{prefix}_Person_{i}" }.SetSkills(skills.Select(x => skillsByName[x])))
				.ToArray();

			objectCreator.CreatePeople(people);

			scope = new ORFilterElement<Person>(people.Select(x => PersonExposers.Id.Equal(x.Id)).ToArray());

			return people;
		}
	}
}
