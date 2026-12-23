namespace Skyline.DataMiner.Solutions.PeopleAndOrganizations.API.Querying
{
	using System;
	using System.Collections.Generic;
	using System.Linq;

	using Skyline.DataMiner.Net.Apps.DataMinerObjectModel;
	using Skyline.DataMiner.Net.Messages.SLDataGateway;
	using Skyline.DataMiner.Net.Sections;
	using Skyline.DataMiner.SDM;

	using SLDataGateway.API.Querying;
	using SLDataGateway.API.Types.Querying;

	/// <summary>
	/// Reads objects with a filter on skill names.
	/// </summary>
	/// <remarks>
	/// All skills of an object are stored in one comma-separated DOM field, so DOM can only check whether that text contains a name.
	/// That finds every match, but also objects with a longer name such as "Senior Editor" when filtering on "Editor".
	/// DOM is therefore only used to find candidates. The exact names are checked here, before the limit, count and paging are applied.
	/// </remarks>
	/// <typeparam name="T">The type of the objects to read.</typeparam>
	internal sealed class SkillFilterReader<T> where T : ApiObject
	{
		private readonly DomInstanceFilterTranslator<T> translator;
		private readonly string skillsFieldName;
		private readonly FieldDescriptorID skillsDomField;
		private readonly Func<T, IEnumerable<Skill>> getSkills;
		private readonly Func<IQuery<DomInstance>, IEnumerable<T>> readFromDom;

		public SkillFilterReader(
			DomInstanceFilterTranslator<T> translator,
			Exposer<T, List<string>> skillsExposer,
			FieldDescriptorID skillsDomField,
			Func<T, IEnumerable<Skill>> getSkills,
			Func<IQuery<DomInstance>, IEnumerable<T>> readFromDom)
		{
			if (skillsExposer == null)
			{
				throw new ArgumentNullException(nameof(skillsExposer));
			}

			this.translator = translator ?? throw new ArgumentNullException(nameof(translator));
			this.skillsDomField = skillsDomField ?? throw new ArgumentNullException(nameof(skillsDomField));
			this.getSkills = getSkills ?? throw new ArgumentNullException(nameof(getSkills));
			this.readFromDom = readFromDom ?? throw new ArgumentNullException(nameof(readFromDom));
			skillsFieldName = skillsExposer.fieldName;
		}

		public bool HasSkillFilter(FilterElement<T> filter)
		{
			switch (filter)
			{
				case ANDFilterElement<T> and:
					return and.subFilters.Any(HasSkillFilter);
				case ORFilterElement<T> or:
					return or.subFilters.Any(HasSkillFilter);
				case NOTFilterElement<T> not:
					return HasSkillFilter(not.original);
				default:
					return IsSkillFilter(filter);
			}
		}

		public long Count(IQuery<T> query)
		{
			return Read(query).LongCount();
		}

		public IEnumerable<T> Read(IQuery<T> query)
		{
			if (query == null)
			{
				throw new ArgumentNullException(nameof(query));
			}

			// The limit is not passed to DOM, as candidates that are dropped later would count towards it.
			var candidateQuery = query
				.WithFilter(TranslateToCandidateFilter(query.Filter))
				.WithOrder(translator.TranslateFullOrderBy(query.Order))
				.WithLimit(LimitBy.Default);

			return query.Limit.ExecuteInMemory(ReadMatches(candidateQuery, query.Filter));
		}

		public IEnumerable<IPagedResult<T>> ReadPaged(IQuery<T> query, int pageSize)
		{
			return CreatePages(Read(query), pageSize);
		}

		/// <summary>
		/// Creates a DOM filter that returns at least all objects that match the specified filter.
		/// </summary>
		/// <param name="filter">The filter to translate.</param>
		/// <returns>The DOM filter for the candidates.</returns>
		internal FilterElement<DomInstance> TranslateToCandidateFilter(FilterElement<T> filter)
		{
			var skillFilter = TranslateToCandidateFilter(filter, false);
			var definitionFilter = translator.TranslateFilter(new TRUEFilterElement<T>());

			return skillFilter is TRUEFilterElement<DomInstance> ? definitionFilter : skillFilter.AND(definitionFilter);
		}

		private static IEnumerable<IPagedResult<T>> CreatePages(IEnumerable<T> items, int pageSize)
		{
			var pageNumber = 0;

			using (var enumerator = items.GetEnumerator())
			{
				var hasNext = enumerator.MoveNext();

				while (hasNext)
				{
					var page = new List<T>();

					while (hasNext && page.Count < pageSize)
					{
						page.Add(enumerator.Current);
						hasNext = enumerator.MoveNext();
					}

					yield return new PagedResult<T>(page, pageNumber++, pageSize, hasNext);
				}
			}
		}

		private static IEnumerable<List<T>> CreateBatches(IEnumerable<T> items)
		{
			var batch = new List<T>();

			foreach (var item in items)
			{
				batch.Add(item);

				if (batch.Count == PeopleAndOrganizationsApi.DefaultPageSize)
				{
					yield return batch;
					batch = new List<T>();
				}
			}

			if (batch.Count > 0)
			{
				yield return batch;
			}
		}

		private static FilterElement<K> CombineAll<K>(IEnumerable<FilterElement<K>> filters)
		{
			var remaining = new List<FilterElement<K>>();

			foreach (var filter in filters)
			{
				if (filter is FALSEFilterElement<K>)
				{
					return filter;
				}

				if (filter is not TRUEFilterElement<K>)
				{
					remaining.Add(filter);
				}
			}

			return remaining.Count == 0 ? new TRUEFilterElement<K>() : new ANDFilterElement<K>(remaining.ToArray());
		}

		private static FilterElement<K> CombineAny<K>(IEnumerable<FilterElement<K>> filters)
		{
			var remaining = new List<FilterElement<K>>();

			foreach (var filter in filters)
			{
				if (filter is TRUEFilterElement<K>)
				{
					return filter;
				}

				if (filter is not FALSEFilterElement<K>)
				{
					remaining.Add(filter);
				}
			}

			return remaining.Count == 0 ? new FALSEFilterElement<K>() : new ORFilterElement<K>(remaining.ToArray());
		}

		private static FilterElement<T> Constant(bool value)
		{
			return value ? new TRUEFilterElement<T>() : new FALSEFilterElement<T>();
		}

		/// <summary>
		/// Checks whether two results of <see cref="ApplySkills"/> for the same filter are equal. Conditions without skills are reused from that filter, so these are compared by reference.
		/// </summary>
		private static bool IsSameRemainingFilter(FilterElement<T> first, FilterElement<T> second)
		{
			if (ReferenceEquals(first, second))
			{
				return true;
			}

			switch (first)
			{
				case ANDFilterElement<T> firstAnd when second is ANDFilterElement<T> secondAnd:
					return AreSameRemainingFilters(firstAnd.subFilters, secondAnd.subFilters);
				case ORFilterElement<T> firstOr when second is ORFilterElement<T> secondOr:
					return AreSameRemainingFilters(firstOr.subFilters, secondOr.subFilters);
				case NOTFilterElement<T> firstNot when second is NOTFilterElement<T> secondNot:
					return IsSameRemainingFilter(firstNot.original, secondNot.original);
				default:
					return false;
			}
		}

		private static bool AreSameRemainingFilters(IEnumerable<FilterElement<T>> first, IEnumerable<FilterElement<T>> second)
		{
			var firstFilters = first.ToList();
			var secondFilters = second.ToList();

			return firstFilters.Count == secondFilters.Count
				&& firstFilters.Zip(secondFilters, IsSameRemainingFilter).All(x => x);
		}

		private bool IsSkillFilter(FilterElement<T> filter)
		{
			return filter is ManagedFilterIdentifier managedFilter && managedFilter.getFieldName().fieldName == skillsFieldName;
		}

		private string ParseSkillFilter(FilterElement<T> filter, out bool isContains)
		{
			var managedFilter = (ManagedFilterIdentifier)filter;
			var comparer = managedFilter.getComparer();

			if (comparer != Comparer.Contains && comparer != Comparer.NotContains)
			{
				throw new NotSupportedException($"Comparer '{comparer}' is not supported for field '{skillsFieldName}'. Use Contains or NotContains with the name of one skill.");
			}

			isContains = comparer == Comparer.Contains;

			var name = managedFilter.getValue() as string;
			if (string.IsNullOrWhiteSpace(name))
			{
				throw new ArgumentException("The skill name in the filter cannot be null or empty.", nameof(filter));
			}

			if (name.Contains(",") || name != name.Trim())
			{
				throw new ArgumentException($"'{name}' is not a valid skill name to filter on. Use the name of one skill, without commas and without spaces at the start or end.", nameof(filter));
			}

			return name;
		}

		private FilterElement<DomInstance> TranslateToCandidateFilter(FilterElement<T> filter, bool negate)
		{
			if (!HasSkillFilter(filter))
			{
				return translator.TranslateFilter(negate ? new NOTFilterElement<T>(filter) : filter);
			}

			switch (filter)
			{
				case NOTFilterElement<T> not:
					return TranslateToCandidateFilter(not.original, !negate);
				case ANDFilterElement<T> and:
					var andFilters = and.subFilters.Select(x => TranslateToCandidateFilter(x, negate)).ToList();
					return negate ? CombineAny(andFilters) : CombineAll(andFilters);
				case ORFilterElement<T> or:
					var orFilters = or.subFilters.Select(x => TranslateToCandidateFilter(x, negate)).ToList();
					return negate ? CombineAll(orFilters) : CombineAny(orFilters);
			}

			var name = ParseSkillFilter(filter, out var isContains);

			// Text that contains the name does not prove that the object has the skill, so DOM cannot exclude objects for a negative filter.
			return isContains != negate
				? DomInstanceExposers.FieldValues.DomInstanceField(skillsDomField).Contains(name)
				: new TRUEFilterElement<DomInstance>();
		}

		private IEnumerable<T> ReadMatches(IQuery<DomInstance> candidateQuery, FilterElement<T> filter)
		{
			var filterToCheck = CombineAll(GetFiltersToCheck(filter));
			var skillNames = GetSkillNames(filterToCheck).Distinct().ToList();

			return CreateBatches(readFromDom(candidateQuery))
				.SelectMany(batch => GetMatches(batch, filterToCheck, skillNames));
		}

		/// <summary>
		/// Gets the parts of the filter that DOM did not fully check yet. Parts without skills that always apply are already part of the candidate filter.
		/// </summary>
		private IEnumerable<FilterElement<T>> GetFiltersToCheck(FilterElement<T> filter)
		{
			if (filter is ANDFilterElement<T> and)
			{
				return and.subFilters.SelectMany(GetFiltersToCheck);
			}

			return HasSkillFilter(filter) ? [filter] : [];
		}

		private IEnumerable<string> GetSkillNames(FilterElement<T> filter)
		{
			switch (filter)
			{
				case ANDFilterElement<T> and:
					return and.subFilters.SelectMany(GetSkillNames);
				case ORFilterElement<T> or:
					return or.subFilters.SelectMany(GetSkillNames);
				case NOTFilterElement<T> not:
					return GetSkillNames(not.original);
				default:
					return IsSkillFilter(filter) ? [ParseSkillFilter(filter, out _)] : [];
			}
		}

		private IEnumerable<T> GetMatches(List<T> candidates, FilterElement<T> filter, List<string> skillNames)
		{
			var matchingIds = new HashSet<Guid>();
			var idsToCheck = new List<KeyValuePair<FilterElement<T>, List<Guid>>>();

			// Candidates with the same requested skills need the same remaining check.
			foreach (var group in candidates.GroupBy(x => GetRequestedSkills(x, skillNames)))
			{
				var requestedSkills = new HashSet<string>(group.Key.Split(','), StringComparer.Ordinal);
				var remainingFilter = ApplySkills(filter, requestedSkills);

				if (remainingFilter is FALSEFilterElement<T>)
				{
					continue;
				}

				var ids = group.Select(x => x.Id);

				if (remainingFilter is TRUEFilterElement<T>)
				{
					matchingIds.UnionWith(ids);
					continue;
				}

				// Different skills can leave the same condition, which only needs one DOM query.
				var existingIds = idsToCheck.FirstOrDefault(x => IsSameRemainingFilter(x.Key, remainingFilter)).Value;
				if (existingIds != null)
				{
					existingIds.AddRange(ids);
				}
				else
				{
					idsToCheck.Add(new KeyValuePair<FilterElement<T>, List<Guid>>(remainingFilter, ids.ToList()));
				}
			}

			foreach (var check in idsToCheck)
			{
				matchingIds.UnionWith(ReadMatchingIds(check.Value, check.Key));
			}

			return candidates.Where(x => matchingIds.Contains(x.Id));
		}

		private string GetRequestedSkills(T item, List<string> skillNames)
		{
			var names = new HashSet<string>(getSkills(item).Select(x => x.Name), StringComparer.Ordinal);

			return string.Join(",", skillNames.Where(names.Contains));
		}

		/// <summary>
		/// Replaces the skill filters by their result. What remains can only be checked by DOM.
		/// </summary>
		private FilterElement<T> ApplySkills(FilterElement<T> filter, HashSet<string> skills)
		{
			if (!HasSkillFilter(filter))
			{
				return filter;
			}

			switch (filter)
			{
				case ANDFilterElement<T> and:
					return CombineAll(and.subFilters.Select(x => ApplySkills(x, skills)));
				case ORFilterElement<T> or:
					return CombineAny(or.subFilters.Select(x => ApplySkills(x, skills)));
				case NOTFilterElement<T> not:
					var original = ApplySkills(not.original, skills);
					if (original is TRUEFilterElement<T> || original is FALSEFilterElement<T>)
					{
						return Constant(original is FALSEFilterElement<T>);
					}

					return new NOTFilterElement<T>(original);
			}

			var name = ParseSkillFilter(filter, out var isContains);

			return Constant(skills.Contains(name) == isContains);
		}

		private IEnumerable<Guid> ReadMatchingIds(IEnumerable<Guid> ids, FilterElement<T> filter)
		{
			var idFilter = new ORFilterElement<DomInstance>(ids.Select(x => DomInstanceExposers.Id.Equal(x)).ToArray());

			return readFromDom(idFilter.AND(translator.TranslateFilter(filter)).ToQuery()).Select(x => x.Id);
		}
	}
}
