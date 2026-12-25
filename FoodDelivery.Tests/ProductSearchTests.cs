using FoodDelivery.Data;
using FoodDelivery.DTOs.Product;
using FoodDelivery.Entities;
using FoodDelivery.Service.Implements.Search;
using FoodDelivery.Service.Interfaces.ISearch;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Tests;

public class ProductSearchTests
{
    private readonly ISearchTextNormalizer _normalizer = new VietnameseSearchTextNormalizer();
    private readonly IProductSearchTextBuilder _builder;

    public ProductSearchTests()
    {
        _builder = new ProductSearchTextBuilder(_normalizer);
    }

    [Fact]
    public void Normalizer_RemovesVietnameseDiacriticsHandlesDAndCollapsesPunctuation()
    {
        var result = _normalizer.Normalize("  Cá Nục Hấp Đà Nẵng - Đậm Đà (Đặc Sản)!  ");

        Assert.Equal("ca nuc hap da nang dam da dac san", result);
        Assert.Equal("my bo", _normalizer.Normalize("mỳ bò"));
        Assert.Equal("my bo to dac biet", _normalizer.Normalize("MỲ BÒ (tô đặc biệt)"));
        Assert.Equal("mi quang ech luon sua", _normalizer.Normalize("Mì Quảng Ếch Lươn Sứa"));
        Assert.Equal("pho ga", _normalizer.Normalize("Phơ\u0309 Ga\u0300")); // NFD combining marks
        Assert.Equal(
            new[] { "ca", "nuc", "hap", "da", "nang", "dam", "dac", "san" },
            _normalizer.Tokenize("Cá Nục Hấp Đà Nẵng - Đậm Đà (Đặc Sản)"));
    }

    [Fact]
    public void SearchTextBuilder_CombinesProductCategoryRestaurantDescriptionAndTruncatesAt1200()
    {
        var built = _builder.Build(
            "Bún Bò Huế Đặc Biệt",
            "Nước dùng đậm đà chuẩn vị Huế",
            "Món Nước",
            "Quán Bà Đỏ");

        Assert.Equal("bun bo hue dac biet mon nuoc quan ba do nuoc dung dam da chuan vi hue", built);

        var veryLong = _builder.Build("Món ngon", new string('a', 1500), "Cơm", "Quán A");
        Assert.True(veryLong.Length <= 1200);
    }

    [Fact]
    public void PostgresLevel2Strategy_GeneratesILikeFtsAndPgTrgmWordSimilaritySql()
    {
        var options = new DbContextOptionsBuilder<FoodContext>()
            .UseNpgsql("Host=localhost;Database=fake_db;Username=postgres;Password=postgres")
            .Options;

        using var context = new FoodContext(options);
        var strategy = new PostgresLevel2SearchStrategy();

        var normalized = _normalizer.Normalize("cá nụp hấp");
        var tokens = _normalizer.Tokenize("cá nụp hấp");

        var query = strategy.ApplyTextFilter(context.Products.AsNoTracking(), normalized, tokens);
        query = strategy.ApplyRelevanceOrder(query, normalized);

        var sql = query.ToQueryString();

        Assert.Contains("ILIKE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("to_tsvector", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("plainto_tsquery", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("word_similarity", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SearchAsync_FindsUnaccentedVietnameseByDishCategoryRestaurantAndFiltersCorrectly()
    {
        await using var harness = await SearchTestHarness.CreateAsync(_builder);

        var searchService = harness.CreateSearchService();

        // 1. Tìm không dấu theo tên món ("ca nuc" -> "Cá Nục Hấp Đà Nẵng")
        var caNucResult = await searchService.SearchAsync(new ProductSearchCriteria
        {
            Query = "ca nuc",
            Page = 1,
            PageSize = 10
        });
        Assert.True(caNucResult.IsSuccess);
        var caNucItems = caNucResult.Data!.Data.ToList();
        Assert.Single(caNucItems);
        Assert.Equal("Cá Nục Hấp Đà Nẵng", caNucItems[0].Name);

        // 2. Tìm theo tên quán ("highland") — chỉ trả về món của quán đã duyệt (Approved)
        var highlandResult = await searchService.SearchAsync(new ProductSearchCriteria
        {
            Query = "highland",
            Page = 1,
            PageSize = 10
        });
        Assert.True(highlandResult.IsSuccess);
        Assert.Equal(2, highlandResult.Data!.Meta.TotalCount);
        Assert.All(highlandResult.Data.Data, item => Assert.Equal("Highland Đà Nẵng", item.RestaurantName));

        // 3. Lọc khoảng giá (kể cả khi truyền ngược min > max vẫn tự động chuẩn hóa) + Chỉ món còn hàng + Sắp xếp giá tăng dần
        var filteredResult = await searchService.SearchAsync(new ProductSearchCriteria
        {
            MinPrice = 120_000m,
            MaxPrice = 40_000m,
            OnlyAvailable = true,
            SortBy = ProductSortKeys.PriceAsc,
            Page = 1,
            PageSize = 10
        });
        Assert.True(filteredResult.IsSuccess);
        var items = filteredResult.Data!.Data.ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal("Bún Bò Huế Đặc Biệt", items[0].Name);
        Assert.Equal("Cá Nục Hấp Đà Nẵng", items[1].Name);
        Assert.True(items[0].Price <= items[1].Price);
    }

    [Fact]
    public async Task SuggestAsync_ReturnsTopRelevantSuggestionsForAutocomplete()
    {
        await using var harness = await SearchTestHarness.CreateAsync(_builder);
        var searchService = harness.CreateSearchService();

        var suggestions = await searchService.SuggestAsync("bun bo", limit: 5);

        Assert.True(suggestions.IsSuccess);
        Assert.Single(suggestions.Data!);
        Assert.Equal("Bún Bò Huế Đặc Biệt", suggestions.Data![0].Name);
        Assert.Equal("Quán Bà Đỏ", suggestions.Data[0].RestaurantName);
    }

    [Fact]
    public async Task SearchTextSyncService_UpdatesProductsWhenCategoryOrRestaurantRenamed()
    {
        await using var harness = await SearchTestHarness.CreateAsync(_builder);
        var syncService = new ProductSearchTextSyncService(harness.Context, _builder);
        var searchService = harness.CreateSearchService();

        var restaurant = await harness.Context.Restaurants.FindAsync(harness.HighlandRestaurantId);
        restaurant!.Name = "Bếp Biển Miền Trung";
        await harness.Context.SaveChangesAsync();

        await syncService.SyncForRestaurantAsync(harness.HighlandRestaurantId);

        var result = await searchService.SearchAsync(new ProductSearchCriteria { Query = "bep bien" });
        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Data!.Meta.TotalCount);
    }

    [Fact]
    public async Task OpenClosedPrinciple_CustomFilterSpecificationExtendsSearchWithoutModifyingService()
    {
        await using var harness = await SearchTestHarness.CreateAsync(_builder);

        var customSpecs = new IProductFilterSpecification[]
        {
            new CategoryFilterSpecification(),
            new RestaurantFilterSpecification(),
            new PriceRangeFilterSpecification(),
            new AvailabilityFilterSpecification(),
            new FeaturedOnlyExtensionFilterSpec()
        };

        var searchService = harness.CreateSearchService(customSpecs);
        var result = await searchService.SearchAsync(new ProductSearchCriteria { Page = 1, PageSize = 10 });

        Assert.True(result.IsSuccess);
        var featuredItems = result.Data!.Data.ToList();
        Assert.Single(featuredItems);
        Assert.True(featuredItems[0].IsFeatured);
    }

    private sealed class FeaturedOnlyExtensionFilterSpec : IProductFilterSpecification
    {
        public IQueryable<Product> Apply(IQueryable<Product> query, ProductSearchCriteria criteria)
            => query.Where(p => p.IsFeatured);
    }

    private sealed class SearchTestHarness : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        public FoodContext Context { get; }
        public Guid HighlandRestaurantId { get; }

        private SearchTestHarness(SqliteConnection connection, FoodContext context, Guid highlandRestaurantId)
        {
            _connection = connection;
            Context = context;
            HighlandRestaurantId = highlandRestaurantId;
        }

        public static async Task<SearchTestHarness> CreateAsync(IProductSearchTextBuilder builder)
        {
            var connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();

            var options = new DbContextOptionsBuilder<FoodContext>()
                .UseSqlite(connection)
                .Options;

            var context = new FoodContext(options);
            await context.Database.EnsureCreatedAsync();

            var owner = new User
            {
                Id = Guid.NewGuid(),
                Email = "owner_search@test.com",
                PasswordHash = new byte[] { 1, 2, 3 },
                PasswordSalt = new byte[] { 4, 5, 6 },
                FullName = "Owner Search",
                Phone = "0901234567"
            };
            context.Users.Add(owner);

            var approvedHighland = new Restaurant
            {
                Id = Guid.NewGuid(),
                OwnerId = owner.Id,
                Name = "Highland Đà Nẵng",
                Address = "123 Lê Duẩn",
                Phone = "0901111111",
                ApplicationStatus = RestaurantApplicationStatus.Approved,
                IsOpen = true
            };
            var approvedBaDo = new Restaurant
            {
                Id = Guid.NewGuid(),
                OwnerId = owner.Id,
                Name = "Quán Bà Đỏ",
                Address = "45 Hoàng Diệu",
                Phone = "0902222222",
                ApplicationStatus = RestaurantApplicationStatus.Approved,
                IsOpen = true
            };
            var pendingRestaurant = new Restaurant
            {
                Id = Guid.NewGuid(),
                OwnerId = owner.Id,
                Name = "Quán Chưa Duyệt",
                Address = "99 Nguyễn Văn Linh",
                Phone = "0903333333",
                ApplicationStatus = RestaurantApplicationStatus.Pending,
                IsOpen = true
            };
            context.Restaurants.AddRange(approvedHighland, approvedBaDo, pendingRestaurant);

            var seafoodCategory = new Category { Id = Guid.NewGuid(), Name = "Hải Sản", RestaurantId = approvedHighland.Id, CreatedAt = DateTime.UtcNow };
            var noodleCategory = new Category { Id = Guid.NewGuid(), Name = "Món Nước", RestaurantId = approvedBaDo.Id, CreatedAt = DateTime.UtcNow };
            var pendingCategory = new Category { Id = Guid.NewGuid(), Name = "Đồ Ăn", RestaurantId = pendingRestaurant.Id, CreatedAt = DateTime.UtcNow };
            context.Categories.AddRange(seafoodCategory, noodleCategory, pendingCategory);

            var products = new[]
            {
                new Product
                {
                    Id = Guid.NewGuid(),
                    RestaurantId = approvedHighland.Id,
                    CategoryId = seafoodCategory.Id,
                    Name = "Cá Nục Hấp Đà Nẵng",
                    Description = "Cá nục hấp gừng thơm ngon cuốn bánh tráng",
                    SearchText = builder.Build("Cá Nục Hấp Đà Nẵng", "Cá nục hấp gừng thơm ngon cuốn bánh tráng", seafoodCategory.Name, approvedHighland.Name),
                    Price = 110_000m,
                    CostPrice = 65_000m,
                    IsAvailable = true,
                    IsFeatured = true
                },
                new Product
                {
                    Id = Guid.NewGuid(),
                    RestaurantId = approvedHighland.Id,
                    CategoryId = seafoodCategory.Id,
                    Name = "Hến Xúc Bánh Tráng",
                    Description = "Hến xào sả ớt ăn kèm bánh tráng giòn",
                    SearchText = builder.Build("Hến Xúc Bánh Tráng", "Hến xào sả ớt ăn kèm bánh tráng giòn", seafoodCategory.Name, approvedHighland.Name),
                    Price = 60_000m,
                    CostPrice = 30_000m,
                    IsAvailable = false,
                    IsFeatured = false
                },
                new Product
                {
                    Id = Guid.NewGuid(),
                    RestaurantId = approvedBaDo.Id,
                    CategoryId = noodleCategory.Id,
                    Name = "Bún Bò Huế Đặc Biệt",
                    Description = "Nước dùng đậm đà chả cua giò heo",
                    SearchText = builder.Build("Bún Bò Huế Đặc Biệt", "Nước dùng đậm đà chả cua giò heo", noodleCategory.Name, approvedBaDo.Name),
                    Price = 55_000m,
                    CostPrice = 28_000m,
                    IsAvailable = true,
                    IsFeatured = false
                },
                new Product
                {
                    Id = Guid.NewGuid(),
                    RestaurantId = pendingRestaurant.Id,
                    CategoryId = pendingCategory.Id,
                    Name = "Cá Nục Chiên Giòn",
                    Description = "Món thuộc quán chưa duyệt không được hiển thị",
                    SearchText = builder.Build("Cá Nục Chiên Giòn", "Món thuộc quán chưa duyệt", pendingCategory.Name, pendingRestaurant.Name),
                    Price = 45_000m,
                    CostPrice = 20_000m,
                    IsAvailable = true,
                    IsFeatured = false
                }
            };
            context.Products.AddRange(products);
            await context.SaveChangesAsync();

            return new SearchTestHarness(connection, context, approvedHighland.Id);
        }

        public ProductSearchService CreateSearchService(IEnumerable<IProductFilterSpecification>? customSpecs = null)
        {
            var normalizer = new VietnameseSearchTextNormalizer();
            var specs = customSpecs ?? new IProductFilterSpecification[]
            {
                new CategoryFilterSpecification(),
                new RestaurantFilterSpecification(),
                new PriceRangeFilterSpecification(),
                new AvailabilityFilterSpecification()
            };
            var textStrategies = new IProductTextSearchStrategy[]
            {
                new PostgresLevel2SearchStrategy(),
                new FallbackProductSearchStrategy()
            };
            var sortStrategies = new IProductSortStrategy[]
            {
                new RelevanceSortStrategy(),
                new PopularSortStrategy(),
                new PriceAscSortStrategy(),
                new PriceDescSortStrategy(),
                new RatingSortStrategy(),
                new NewestSortStrategy()
            };
            var sortResolver = new ProductSortStrategyResolver(sortStrategies);

            return new ProductSearchService(Context, normalizer, specs, textStrategies, sortResolver);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
