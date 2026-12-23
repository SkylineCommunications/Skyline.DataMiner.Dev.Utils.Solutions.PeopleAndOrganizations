namespace RT_PeopleAndOrganizations.PeopleOrganization.Teams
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

		private FilterElement<Team> scope = new FALSEFilterElement<Team>();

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
			var teams = CreateTeams(["Senior Editor"], ["Camera", "Editor"], ["Editor2"], ["Audio"], []);

			AssertMatches(TeamExposers.Skills.Contains("Editor"), teams[1]);
			AssertMatches(TeamExposers.Skills.NotContains("Editor"), teams[0], teams[2], teams[3], teams[4]);
		}

		[TestMethod]
		public void CombinesWithOtherFilters()
		{
			var teams = CreateTeams(["Editor"], ["Senior Editor"], []);
			var editor = TeamExposers.Skills.Contains("Editor");

			AssertMatches(editor.AND(TeamExposers.State.UncheckedEqual(TeamState.Draft)), teams[0]);
			AssertMatches(editor.OR(TeamExposers.Name.Equal(teams[2].Name)), teams[0], teams[2]);
			AssertMatches(new NOTFilterElement<Team>(editor.OR(TeamExposers.Name.Equal(teams[2].Name))), teams[1]);
		}

		[TestMethod]
		public void AppliesLimitToExactMatches()
		{
			var teams = CreateTeams(["Senior Editor"], ["Editor"], ["Editor"]);
			var query = scope.AND(TeamExposers.Skills.Contains("Editor")).ToQuery().OrderBy(TeamExposers.Name, false).WithLimit(LimitBy.Default.WithLimit(1));

			QueryAssert.Read(TestContext.Api.Teams, [teams[1]], query);
			QueryAssert.Count(TestContext.Api.Teams, [teams[1]], query);
			QueryAssert.ReadPaged(TestContext.Api.Teams, [teams[1]], query, 1);
		}

		private void AssertMatches(FilterElement<Team> filter, params Team[] expected)
		{
			var scopedFilter = scope.AND(filter);
			var query = scopedFilter.ToQuery().OrderBy(TeamExposers.Name, false);
			var expectedIds = expected.Select(x => x.Id).ToList();

			QueryAssert.Read(TestContext.Api.Teams, expected, query);
			QueryAssert.Count(TestContext.Api.Teams, expected, query);
			QueryAssert.ReadPaged(TestContext.Api.Teams, expected, query, 2);

			CollectionAssert.AreEquivalent(expectedIds, TestContext.Api.Teams.Read(scopedFilter).Select(x => x.Id).ToList());
			CollectionAssert.AreEquivalent(expectedIds, TestContext.Api.Teams.ReadPaged(scopedFilter, 2).SelectMany(x => x).Select(x => x.Id).ToList());
			Assert.AreEqual(expected.Length, TestContext.Api.Teams.Count(scopedFilter));
		}

		private Team[] CreateTeams(params string[][] skillsPerTeam)
		{
			var prefix = Guid.NewGuid();

			var skillsByName = objectCreator.GetOrCreateSkills(skillsPerTeam.SelectMany(x => x)).ToDictionary(x => x.Name);

			var teams = skillsPerTeam
				.Select((skills, i) => new Team { Name = $"{prefix}_Team_{i}" }.SetSkills(skills.Select(x => skillsByName[x])))
				.ToArray();

			objectCreator.CreateTeams(teams);

			scope = new ORFilterElement<Team>(teams.Select(x => TeamExposers.Id.Equal(x.Id)).ToArray());

			return teams;
		}
	}
}
