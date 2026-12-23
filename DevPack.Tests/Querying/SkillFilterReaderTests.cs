namespace RT_PeopleAndOrganizations.Querying
{
	using System;
	using System.Collections.Generic;
	using System.Linq;

	using Skyline.DataMiner.Net.Apps.DataMinerObjectModel;
	using Skyline.DataMiner.Net.Messages.SLDataGateway;
	using Skyline.DataMiner.Solutions.PeopleAndOrganizations.API;
	using Skyline.DataMiner.Solutions.PeopleAndOrganizations.API.Querying;
	using Skyline.DataMiner.Solutions.PeopleAndOrganizations.Storage.DOM.SlcPeople_Organizations;

	using SLDataGateway.API.Querying;
	using SLDataGateway.API.Types.Querying;

	/// <summary>
	/// Validates which queries are sent to DOM for a filter on skills, and how their results are processed.
	/// </summary>
	[TestClass]
	public class SkillFilterReaderTests
	{
		private readonly List<IQuery<DomInstance>> domQueries = [];

		private IEnumerable<Team> candidates = [];
		private int candidatesRead;

		[TestMethod]
		public void ReadDoesNotPassLimitToDom()
		{
			candidates = [CreateTeam("Senior Editor"), CreateTeam("Editor"), CreateTeam("Editor")];

			var teams = CreateReader().Read(TeamExposers.Skills.Contains("Editor").ToQuery().OrderBy(TeamExposers.Name, false).WithLimit(LimitBy.Default.WithLimit(1))).ToList();

			Assert.AreSame(candidates.ElementAt(1), teams.Single());
			Assert.AreEqual(1, domQueries.Count);
			Assert.AreEqual(LimitBy.Default.Limit, domQueries[0].Limit.Limit);
			Assert.AreEqual(1, domQueries[0].Order.Elements.Count());
		}

		[TestMethod]
		public void ReadStopsWhenLimitIsReached()
		{
			candidates = Enumerable.Range(0, 1000).Select(_ => CreateTeam("Editor"));

			var teams = CreateReader().Read(TeamExposers.Skills.Contains("Editor").ToQuery().WithLimit(LimitBy.Default.WithLimit(1))).ToList();

			Assert.AreEqual(1, teams.Count);
			Assert.IsTrue(candidatesRead <= PeopleAndOrganizationsApi.DefaultPageSize, $"{candidatesRead} candidates were read.");
		}

		[TestMethod]
		public void ReadPagedFillsPagesAcrossCandidateBatches()
		{
			candidates = Enumerable.Range(0, 1000).Select(i => CreateTeam(i % 100 == 99 ? "Editor" : "Senior Editor")).ToList();
			var expected = candidates.Where((_, i) => i % 100 == 99).ToList();

			var pages = CreateReader().ReadPaged(TeamExposers.Skills.Contains("Editor").ToQuery(), 5).ToList();

			CollectionAssert.AreEqual(expected, pages.SelectMany(x => x).ToList());
			CollectionAssert.AreEqual(new[] { 5, 5 }, pages.Select(x => x.Count()).ToArray());
			CollectionAssert.AreEqual(new[] { 0, 1 }, pages.Select(x => x.PageNumber).ToArray());
			CollectionAssert.AreEqual(new[] { true, false }, pages.Select(x => x.HasNextPage).ToArray());
		}

		[TestMethod]
		public void ReadPagedWithoutMatchesReturnsNoPages()
		{
			candidates = [CreateTeam("Senior Editor")];

			Assert.IsFalse(CreateReader().ReadPaged(TeamExposers.Skills.Contains("Editor").ToQuery(), 5).Any());
		}

		[TestMethod]
		public void AdditionalConditionsDoNotNeedAnotherDomQuery()
		{
			candidates = [CreateTeam("Editor")];

			var filter = TeamExposers.Name.Equal("A").AND(TeamExposers.IsBookable.Equal(true)).AND(TeamExposers.Skills.Contains("Editor"));

			Assert.AreEqual(1, CreateReader().Count(filter.ToQuery()));
			Assert.AreEqual(1, domQueries.Count);
		}

		[TestMethod]
		public void AlternativeConditionsAreCheckedByDomForUndecidedCandidatesOnly()
		{
			var editor = CreateTeam("Editor");
			var other = CreateTeam("Senior Editor");
			candidates = [editor, other];

			var filter = TeamExposers.Skills.Contains("Editor").OR(TeamExposers.IsBookable.Equal(true));
			CreateReader().Count(filter.ToQuery());

			Assert.AreEqual(2, domQueries.Count);

			var query = domQueries[1].Filter.ToString();
			StringAssert.Contains(query, other.Id.ToString());
			Assert.IsFalse(query.Contains(editor.Id.ToString()));
		}

		[TestMethod]
		public void CandidatesWithSameRemainingConditionShareDomQuery()
		{
			var undecided = new[] { CreateTeam(), CreateTeam("Editor"), CreateTeam("Audio"), CreateTeam("Camera"), CreateTeam("Editor", "Audio") };
			var decided = CreateTeam("Editor", "Audio", "Camera");
			candidates = [.. undecided, decided];

			var allSkills = TeamExposers.Skills.Contains("Editor").AND(TeamExposers.Skills.Contains("Audio")).AND(TeamExposers.Skills.Contains("Camera"));
			var filter = allSkills.OR(TeamExposers.IsBookable.Equal(true));

			foreach (var filterToRead in new[] { filter, new NOTFilterElement<Team>(filter) })
			{
				domQueries.Clear();
				CreateReader().Count(filterToRead.ToQuery());

				Assert.AreEqual(2, domQueries.Count);
				AssertQueriedTeams(domQueries[1], undecided);
			}
		}

		[TestMethod]
		public void CandidatesWithDifferentRemainingConditionsUseSeparateDomQueries()
		{
			var editor = CreateTeam("Editor");
			var audio = CreateTeam("Audio");
			var both = CreateTeam("Editor", "Audio");
			candidates = [editor, audio, both, CreateTeam()];

			var filter = TeamExposers.Skills.Contains("Editor").AND(TeamExposers.Name.Equal("A"))
				.OR(TeamExposers.Skills.Contains("Audio").AND(TeamExposers.Name.Equal("B")));
			CreateReader().Count(filter.ToQuery());

			Assert.AreEqual(4, domQueries.Count);
			AssertQueriedTeams(domQueries[1], editor);
			AssertQueriedTeams(domQueries[2], audio);
			AssertQueriedTeams(domQueries[3], both);
		}

		[TestMethod]
		public void CandidateFilterContainsSkillName()
		{
			var expected = SkillsContains("Editor").AND(DefinitionFilter);

			AssertCandidateFilter(expected, TeamExposers.Skills.Contains("Editor"));
			AssertCandidateFilter(expected, new NOTFilterElement<Team>(TeamExposers.Skills.NotContains("Editor")));
		}

		[TestMethod]
		public void CandidateFilterDoesNotExcludeOnSkillName()
		{
			AssertCandidateFilter(DefinitionFilter, TeamExposers.Skills.NotContains("Editor"));
			AssertCandidateFilter(DefinitionFilter, new NOTFilterElement<Team>(TeamExposers.Skills.Contains("Editor")));
			AssertCandidateFilter(DefinitionFilter, TeamExposers.IsBookable.Equal(true).OR(TeamExposers.Skills.NotContains("Editor")));
			AssertCandidateFilter(DefinitionFilter, new NOTFilterElement<Team>(TeamExposers.IsBookable.Equal(true).AND(TeamExposers.Skills.Contains("Editor"))));
		}

		[TestMethod]
		public void HasSkillFilterFindsNestedFilters()
		{
			var reader = CreateReader();
			var skillFilter = TeamExposers.Skills.Contains("Editor");
			var nameFilter = TeamExposers.Name.Equal("A");

			Assert.IsTrue(reader.HasSkillFilter(skillFilter));
			Assert.IsTrue(reader.HasSkillFilter(nameFilter.AND(new NOTFilterElement<Team>(nameFilter.OR(skillFilter)))));
			Assert.IsFalse(reader.HasSkillFilter(nameFilter.AND(new NOTFilterElement<Team>(nameFilter.OR(nameFilter)))));
			Assert.IsFalse(reader.HasSkillFilter(new TRUEFilterElement<Team>()));
		}

		[TestMethod]
		public void OrderingOnSkillsThrows()
		{
			var query = TeamExposers.Skills.Contains("Editor").ToQuery().WithOrder(new OrderBy([OrderByElement.Default.WithFieldExposer(TeamExposers.Skills)]));

			Assert.ThrowsException<NotSupportedException>(() => CreateReader().Read(query));
		}

		private static FilterElement<DomInstance> DefinitionFilter => new TeamFilterTranslator().TranslateFilter(new TRUEFilterElement<Team>());

		private static FilterElement<DomInstance> SkillsContains(string name)
		{
			return DomInstanceExposers.FieldValues.DomInstanceField(SlcPeople_OrganizationsIds.Sections.TeamInformation.TeamSkills).Contains(name);
		}

		private static Team CreateTeam(params string[] skills)
		{
			return new Team { Name = "Team" }.SetSkills(skills.Select(x => new Skill(x)));
		}

		private void AssertQueriedTeams(IQuery<DomInstance> query, params Team[] expected)
		{
			var filter = query.Filter.ToString();

			CollectionAssert.AreEquivalent(expected, candidates.Where(x => filter.Contains(x.Id.ToString())).ToList());
		}

		private void AssertCandidateFilter(FilterElement<DomInstance> expected, FilterElement<Team> filter)
		{
			Assert.AreEqual(expected.ToString(), CreateReader().TranslateToCandidateFilter(filter).ToString());
		}

		private SkillFilterReader<Team> CreateReader()
		{
			return new SkillFilterReader<Team>(
				new TeamFilterTranslator(),
				TeamExposers.Skills,
				SlcPeople_OrganizationsIds.Sections.TeamInformation.TeamSkills,
				team => team.Skills,
				query =>
				{
					domQueries.Add(query);
					return candidates.Select(team =>
					{
						candidatesRead++;
						return team;
					});
				});
		}
	}
}
