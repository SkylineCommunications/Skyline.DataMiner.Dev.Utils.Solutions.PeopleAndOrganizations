namespace Skyline.DataMiner.Solutions.PeopleAndOrganizations.API
{
	using System;
	using System.Collections.Generic;
	using System.Linq;

	using Skyline.DataMiner.Net.Jobs;
	using Skyline.DataMiner.Net.Apps.DataMinerObjectModel;
	using Skyline.DataMiner.Net.Messages.SLDataGateway;
	using Skyline.DataMiner.SDM;
	using Skyline.DataMiner.Solutions.PeopleAndOrganizations.API.Querying;
	using Skyline.DataMiner.Solutions.PeopleAndOrganizations.Storage.DOM.SlcPeople_Organizations;
	using Skyline.DataMiner.Utils.DOM.Extensions;

	using SLDataGateway.API.Querying;
	using SLDataGateway.API.Types.Querying;

	internal class PeopleRepository : Repository, IPeopleRepository
	{
		private readonly PersonFilterTranslator filterTranslator = new PersonFilterTranslator();
		private readonly SkillFilterReader<Person> skillFilterReader;

		public PeopleRepository(PeopleAndOrganizationsApi api) : base(api)
		{
			skillFilterReader = new SkillFilterReader<Person>(
				filterTranslator,
				PersonExposers.Skills,
				SlcPeople_OrganizationsIds.Sections.PeopleInformation.PersonalSkills,
				person => person.Skills,
				query => Api.DomHelpers.SlcPeopleOrganizationHelper.GetPeople(query).Select(x => new Person(x)));
		}

		public Person Activate(Person person)
		{
			if (person == null)
			{
				throw new ArgumentNullException(nameof(person));
			}

			return Activate(person.Id);
		}

		public Person Activate(Guid personId)
		{
			var person = Read(personId);
			if (person == null)
			{
				return null;
			}

			if (!DomPersonHandler.TryActivate(Api, [person], out var result))
			{
				result.ThrowSingleException(person.Id);
			}

			return new Person(result.SuccessfulItems.Single());
		}

		public IReadOnlyCollection<Person> Activate(IEnumerable<Person> people)
		{
			if (people == null)
			{
				throw new ArgumentNullException(nameof(people));
			}

			return Activate(people.Select(x => x.Id).ToArray());
		}

		public IReadOnlyCollection<Person> Activate(IEnumerable<Guid> personIds)
		{
			if (personIds == null)
			{
				throw new ArgumentNullException(nameof(personIds));
			}

			var people = Read(personIds);
			if (!DomPersonHandler.TryActivate(Api, people?.ToList(), out var result))
			{
				result.ThrowBulkException();
			}

			return result.SuccessfulItems.Select(x => new Person(x)).ToList();
		}

		public long Count()
		{
			return Count(new TRUEFilterElement<Person>());
		}

		public long Count(FilterElement<Person> filter)
		{
			if (filter == null)
			{
				throw new ArgumentNullException(nameof(filter));
			}

			if (filter.isEmpty())
			{
				return 0;
			}

			if (skillFilterReader.HasSkillFilter(filter))
			{
				return skillFilterReader.Count(filter.ToQuery());
			}

			return Api.DomHelpers.SlcPeopleOrganizationHelper.CountPeopleOrganizationInstances(filterTranslator.TranslateFilter(filter));
		}

		public long Count(IQuery<Person> query)
		{
			if (query == null)
			{
				throw new ArgumentNullException(nameof(query));
			}

			if (query.Filter.isEmpty())
			{
				return 0;
			}

			if (skillFilterReader.HasSkillFilter(query.Filter))
			{
				return skillFilterReader.Count(query);
			}

			return Api.DomHelpers.SlcPeopleOrganizationHelper.CountPeopleOrganizationInstances(TranslateToDomQuery(query));
		}

		public IReadOnlyCollection<Person> Create(IEnumerable<Person> oToCreate)
		{
			if (oToCreate == null)
			{
				throw new ArgumentNullException(nameof(oToCreate));
			}

			var list = oToCreate.ToList();

			var existingPeople = list.Where(x => !x.IsNew);
			if (existingPeople.Any())
			{
				throw new InvalidOperationException("Not possible to use method Create for existing people. Use CreateOrUpdate or Update instead.");
			}

			if (!DomPersonHandler.TryCreateOrUpdate(Api, list, out var result))
			{
				result.ThrowBulkException();
			}

			return result.SuccessfulItems.Select(x => new Person(x)).ToList();
		}

		public Person Create(Person oToCreate)
		{
			if (oToCreate == null)
			{
				throw new ArgumentNullException(nameof(oToCreate));
			}

			if (!oToCreate.IsNew)
			{
				throw new InvalidOperationException("Not possible to use method Create for existing person. Use CreateOrUpdate or Update instead.");
			}

			if (!DomPersonHandler.TryCreateOrUpdate(Api, [oToCreate], out var result))
			{
				result.ThrowSingleException(oToCreate.Id);
			}

			return new Person(result.SuccessfulItems.Single());
		}

		public IReadOnlyCollection<Person> CreateOrUpdate(IEnumerable<Person> oToCreateOrUpdate)
		{
			if (oToCreateOrUpdate == null)
			{
				throw new ArgumentNullException(nameof(oToCreateOrUpdate));
			}

			var list = oToCreateOrUpdate.ToList();

			if (!DomPersonHandler.TryCreateOrUpdate(Api, list, out var result))
			{
				result.ThrowBulkException();
			}

			return result.SuccessfulItems.Select(x => new Person(x)).ToList();
		}

		public void Delete(Guid apiObjectId)
		{
			var toDelete = Read(apiObjectId);
			if (toDelete == null)
			{
				return;
			}

			if (!DomPersonHandler.TryDelete(Api, [toDelete], out var result))
			{
				result.ThrowSingleException(toDelete.Id);
			}
		}

		public void Delete(IEnumerable<Guid> apiObjectIds)
		{
			if (apiObjectIds == null)
			{
				throw new ArgumentNullException(nameof(apiObjectIds));
			}

			var toDelete = Read(apiObjectIds.ToArray());

			if (!DomPersonHandler.TryDelete(Api, toDelete?.ToList(), out var result))
			{
				result.ThrowBulkException();
			}
		}

		public void Delete(IEnumerable<Person> oToDelete)
		{
			if (oToDelete == null)
			{
				throw new ArgumentNullException(nameof(oToDelete));
			}

			Delete(oToDelete.Select(x => x.Id).ToArray());
		}

		public void Delete(Person oToDelete)
		{
			if (oToDelete == null)
			{
				throw new ArgumentNullException(nameof(oToDelete));
			}

			Delete(oToDelete.Id);
		}

		public Person Deprecate(Person person)
		{
			if (person == null)
			{
				throw new ArgumentNullException(nameof(person));
			}

			return Deprecate(person.Id);
		}

		public Person Deprecate(Guid personId)
		{
			var person = Read(personId);
			if (person == null)
			{
				return null;
			}

			if (!DomPersonHandler.TryDeprecate(Api, [person], out var result))
			{
				result.ThrowSingleException(person.Id);
			}

			return new Person(result.SuccessfulItems.Single());
		}

		public IReadOnlyCollection<Person> Deprecate(IEnumerable<Person> people)
		{
			if (people == null)
			{
				throw new ArgumentNullException(nameof(people));
			}

			return Deprecate(people.Select(x => x.Id).ToArray());
		}

		public IReadOnlyCollection<Person> Deprecate(IEnumerable<Guid> personIds)
		{
			if (personIds == null)
			{
				throw new ArgumentNullException(nameof(personIds));
			}

			var people = Read(personIds);
			if (!DomPersonHandler.TryDeprecate(Api, people?.ToList(), out var result))
			{
				result.ThrowBulkException();
			}

			return result.SuccessfulItems.Select(x => new Person(x)).ToList();
		}

		public IEnumerable<Person> Read()
		{
			return Read(new TRUEFilterElement<Person>());
		}

		public Person Read(Guid id)
		{
			if (id == Guid.Empty)
			{
				throw new ArgumentNullException(nameof(id));
			}

			var person = Read(PersonExposers.Id.Equal(id)).FirstOrDefault();

			return person;
		}

		public IEnumerable<Person> Read(IEnumerable<Guid> ids)
		{
			if (ids == null)
			{
				throw new ArgumentNullException(nameof(ids));
			}

			if (!ids.Any())
			{
				return Array.Empty<Person>();
			}

			return Read(new ORFilterElement<Person>(ids.Select(x => PersonExposers.Id.Equal(x)).ToArray()));
		}

		public IEnumerable<Person> Read(FilterElement<Person> filter)
		{
			if (filter == null)
			{
				throw new ArgumentNullException(nameof(filter));
			}

			if (filter.isEmpty())
			{
				return Enumerable.Empty<Person>();
			}

			if (skillFilterReader.HasSkillFilter(filter))
			{
				return skillFilterReader.Read(filter.ToQuery());
			}

			var people = Api.DomHelpers.SlcPeopleOrganizationHelper.GetPeople(filterTranslator.TranslateFilter(filter));
			return people.Select(x => new Person(x));
		}

		public IEnumerable<Person> Read(IQuery<Person> query)
		{
			if (query == null)
			{
				throw new ArgumentNullException(nameof(query));
			}

			if (query.Filter.isEmpty())
			{
				return Enumerable.Empty<Person>();
			}

			if (skillFilterReader.HasSkillFilter(query.Filter))
			{
				return skillFilterReader.Read(query);
			}

			var people = Api.DomHelpers.SlcPeopleOrganizationHelper.GetPeople(TranslateToDomQuery(query));
			return people.Select(x => new Person(x));
		}

		public IEnumerable<IPagedResult<Person>> ReadPaged()
		{
			return ReadPaged(new TRUEFilterElement<Person>());
		}

		public IEnumerable<IPagedResult<Person>> ReadPaged(int pageSize)
		{
			return ReadPaged(new TRUEFilterElement<Person>(), pageSize);
		}

		public IEnumerable<IPagedResult<Person>> ReadPaged(FilterElement<Person> filter)
		{
			return ReadPaged(filter, PeopleAndOrganizationsApi.DefaultPageSize);
		}

		public IEnumerable<IPagedResult<Person>> ReadPaged(IQuery<Person> query)
		{
			return ReadPaged(query, PeopleAndOrganizationsApi.DefaultPageSize);
		}

		public IEnumerable<IPagedResult<Person>> ReadPaged(FilterElement<Person> filter, int pageSize)
		{
			if (filter == null)
			{
				throw new ArgumentNullException(nameof(filter));
			}

			if (pageSize <= 0)
			{
				throw new ArgumentOutOfRangeException(nameof(pageSize), "Page size must be greater than zero.");
			}

			if (skillFilterReader.HasSkillFilter(filter))
			{
				return skillFilterReader.ReadPaged(filter.ToQuery(), pageSize);
			}

			return ReadPagedIterator(filter, pageSize);
		}

		public IEnumerable<IPagedResult<Person>> ReadPaged(IQuery<Person> query, int pageSize)
		{
			if (query == null)
			{
				throw new ArgumentNullException(nameof(query));
			}

			if (pageSize <= 0)
			{
				throw new ArgumentOutOfRangeException(nameof(pageSize), "Page size must be greater than zero.");
			}

			if (query.Filter.isEmpty())
			{
				return Enumerable.Empty<IPagedResult<Person>>();
			}

			if (skillFilterReader.HasSkillFilter(query.Filter))
			{
				return skillFilterReader.ReadPaged(query, pageSize);
			}

			return ReadPagedIterator(query, pageSize);
		}

		public IReadOnlyCollection<Person> Update(IEnumerable<Person> oToUpdate)
		{
			if (oToUpdate == null)
			{
				throw new ArgumentNullException(nameof(oToUpdate));
			}

			var list = oToUpdate.ToList();

			var newPeople = list.Where(x => x.IsNew);
			if (newPeople.Any())
			{
				throw new InvalidOperationException("Not possible to use method Update for new people. Use Create or CreateOrUpdate instead.");
			}

			if (!DomPersonHandler.TryCreateOrUpdate(Api, list, out var result))
			{
				result.ThrowBulkException();
			}

			return result.SuccessfulItems.Select(x => new Person(x)).ToList();
		}

		public Person Update(Person oToUpdate)
		{
			if (oToUpdate == null)
			{
				throw new ArgumentNullException(nameof(oToUpdate));
			}

			if (oToUpdate.IsNew)
			{
				throw new InvalidOperationException("Not possible to use method Update for new person. Use Create or CreateOrUpdate instead.");
			}

			if (!DomPersonHandler.TryCreateOrUpdate(Api, [oToUpdate], out var result))
			{
				result.ThrowSingleException(oToUpdate.Id);
			}

			return new Person(result.SuccessfulItems.Single());
		}

		private IEnumerable<IPagedResult<Person>> ReadPagedIterator(FilterElement<Person> filter, int pageSize)
		{
			var pageNumber = 0;
			var paramFilter = filterTranslator.TranslateFilter(filter);
			var items = Api.DomHelpers.SlcPeopleOrganizationHelper.GetPeoplePaged(paramFilter, pageSize);
			var enumerator = items.GetEnumerator();
			var hasNext = enumerator.MoveNext();

			while (hasNext)
			{
				var page = enumerator.Current;
				hasNext = enumerator.MoveNext();
				yield return new PagedResult<Person>(page.Select(x => new Person(x)), pageNumber++, pageSize, hasNext);
			}
		}

		private IEnumerable<IPagedResult<Person>> ReadPagedIterator(IQuery<Person> query, int pageSize)
		{
			var pageNumber = 0;
			var items = Api.DomHelpers.SlcPeopleOrganizationHelper.GetPeoplePaged(TranslateToDomQuery(query), pageSize);
			var enumerator = items.GetEnumerator();
			var hasNext = enumerator.MoveNext();

			while (hasNext)
			{
				var page = enumerator.Current;
				hasNext = enumerator.MoveNext();
				yield return new PagedResult<Person>(page.Select(x => new Person(x)), pageNumber++, pageSize, hasNext);
			}
		}

		private IQuery<DomInstance> TranslateToDomQuery(IQuery<Person> query)
		{
			var domFilter = filterTranslator.TranslateFilter(query.Filter);
			var domOrderBy = filterTranslator.TranslateFullOrderBy(query.Order);

			return query
				.WithFilter(domFilter)
				.WithOrder(domOrderBy)
				.WithLimit(query.Limit);
		}
	}
}
