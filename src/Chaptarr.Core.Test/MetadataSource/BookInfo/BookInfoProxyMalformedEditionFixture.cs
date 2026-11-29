using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Moq;
using NLog;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Core.Books;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.BookInfo;
using NzbDrone.Core.MetadataSource.Hardcover;

namespace Chaptarr.Core.Test.MetadataSource.BookInfo
{
    [TestFixture]
    public class BookInfoProxyMalformedEditionFixture
    {
        private const int AuthorId = 154441;

        private static BookInfoProxy CreateProxy(AuthorResource resource, bool compatibility)
        {
            var config = new Mock<IConfigService>();
            config.SetupGet(value => value.BookshelfMatchCompatibility).Returns(compatibility);
            var hardcover = new Mock<IHardcoverMetadataProxy>();
            hardcover.SetupGet(value => value.IsNativeEnabled).Returns(true);
            hardcover.SetupGet(value => value.IsConfigured).Returns(true);
            hardcover.Setup(value => value.GetAuthor(AuthorId.ToString(), false)).Returns(resource);
            var additional = new Mock<IAdditionalBookMetadataProxy>();
            additional.Setup(value => value.ApplyAuthorImageSourcePreference(It.IsAny<Author>(), It.IsAny<Book>()))
                .Returns((Author author, Book _) => author);

            return new BookInfoProxy(
                httpClient: null,
                cachedHttpClient: null,
                goodreadsSearchProxy: null,
                hardcoverSearchClient: null,
                audibleCatalogProxy: null,
                authorService: null,
                bookService: null,
                editionService: null,
                configService: config.Object,
                requestBuilder: null,
                logger: LogManager.GetCurrentClassLogger(),
                cacheManager: new CacheManager(),
                metadataServerHealthGate: Mock.Of<IMetadataServerHealthGate>(),
                additionalBookMetadataProxy: additional.Object,
                hardcoverMetadataProxy: hardcover.Object);
        }

        private static BookResource Edition(int id, string title) => new()
        {
            ForeignId = id,
            Title = title,
            Isbn13 = "9781501129742",
            ReadingFormatId = 3,
            RatingCount = 10,
            AverageRating = 4,
            Contributors = new List<ContributorResource> { new() { ForeignId = AuthorId } }
        };

        private static WorkResource Work(int id, string title, params BookResource[] editions) => new()
        {
            ForeignId = id,
            Title = title,
            ReleaseDate = new DateTime(2016, 6, 7),
            Books = editions.ToList()
        };

        private static AuthorResource Author(params WorkResource[] works) => new()
        {
            ForeignId = AuthorId,
            Name = "Stephen King",
            Works = works.ToList(),
            Series = new List<SeriesResource>()
        };

        [TestCase(false)]
        [TestCase(true)]
        public void should_skip_unusable_editions_and_preserve_both_format_copies(bool compatibility)
        {
            var work = Work(101, "End of Watch (Bill Hodges, #3)",
                null, Edition(1, null), Edition(2, ""), Edition(3, " "),
                Edition(0, "No identity"), Edition(4, "End of  Watch"));
            var source = Author(work);
            var author = CreateProxy(source, compatibility).GetAuthorInfo("hc:154441", useCache: false);

            Assert.That(author.Books, Has.Count.EqualTo(2));
            Assert.That(author.Books.Select(book => book.MediaType),
                Is.EquivalentTo(new[] { BookMediaType.Audiobook, BookMediaType.Ebook }));
            foreach (var book in author.Books)
            {
                Assert.That(book.Editions, Has.Count.EqualTo(1));
                Assert.That(book.Editions[0].HardcoverEditionId, Is.EqualTo("4"));
                Assert.That(book.Editions[0].Title, Is.EqualTo("End of Watch"));
                Assert.That(book.Title, Is.EqualTo(compatibility ? work.Title : "End of Watch"));
                Assert.That(book.Author, Is.SameAs(author));
            }

            Assert.That(work.Books, Has.Count.EqualTo(6), "Provider snapshots must not be mutated");
            Assert.That(author.Books[0].Editions, Is.Not.SameAs(author.Books[1].Editions));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void should_recover_a_missing_work_title_from_a_usable_edition(bool compatibility)
        {
            var source = Author(Work(101, null, Edition(1, null), Edition(2, "End of Watch")));
            var author = CreateProxy(source, compatibility).GetAuthorInfo("hc:154441", useCache: false);
            Assert.That(author.Books, Has.Count.EqualTo(2));
            Assert.That(author.Books.Select(book => book.Title), Has.All.EqualTo("End of Watch"));
        }

        [TestCase(false, "Most Popular Edition")]
        [TestCase(true, "First Valid Edition")]
        public void should_preserve_native_and_compatibility_fallback_title_selection(bool compatibility, string expectedTitle)
        {
            var first = Edition(1, "First Valid Edition");
            var popular = Edition(2, "Most Popular Edition (Series, #2)");
            popular.RatingCount = 100;
            var source = Author(Work(101, null, Edition(3, null), first, popular));
            var author = CreateProxy(source, compatibility).GetAuthorInfo("hc:154441", useCache: false);
            Assert.That(author.Books.Select(book => book.Title), Has.All.EqualTo(expectedTitle));
            Assert.That(author.Books.Select(book => book.Editions.Count), Has.All.EqualTo(2));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void should_skip_untitled_works_without_discarding_other_author_books(bool compatibility)
        {
            var source = Author(null, Work(101, null, null, Edition(1, null)),
                Work(102, "End of Watch", Edition(2, "End of Watch")));
            var author = CreateProxy(source, compatibility).GetAuthorInfo("hc:154441", useCache: false);
            Assert.That(author.Books, Has.Count.EqualTo(2));
            Assert.That(author.Books.Select(book => book.HardcoverBookId), Has.All.EqualTo("hc:102"));
        }

        [Test]
        public void should_handle_missing_editions_during_large_native_author_quality_filtering()
        {
            var works = Enumerable.Range(1, 301).Select(index =>
                Work(index, $"Book {index}", null, Edition(index, $"Book {index}"), Edition(index + 1000, null))).ToArray();
            var source = Author(works);
            var author = CreateProxy(source, false).GetAuthorInfo("hc:154441", useCache: false);
            Assert.That(author.Books, Has.Count.EqualTo(602));
            Assert.That(author.Books.Select(book => book.Editions.Count), Has.All.EqualTo(1));
        }

        [Test]
        public void should_preserve_goodreads_contributor_matching_with_null_edition_entries()
        {
            var source = Author(Work(101, "Goodreads book", null, Edition(1, null), Edition(2, "Goodreads book")));
            source.Works[0].Books[1].Contributors = null;
            source.Works[0].Books[2].Contributors.Insert(0, null);
            var proxy = CreateProxy(source, false);
            var mapper = typeof(BookInfoProxy).GetMethod("MapAuthor", BindingFlags.Instance | BindingFlags.NonPublic);
            var author = (Author)mapper.Invoke(proxy, new object[] { source, "goodreads" });
            Assert.That(author.Books, Has.Count.EqualTo(1));
            Assert.That(author.Books[0].Editions, Has.Count.EqualTo(1));
            Assert.That(author.Books[0].Editions[0].GoodreadsEditionId, Is.EqualTo(2));
        }
    }
}
