
using FoodDelivery.BackgroundServices;
using FoodDelivery.Common;
using FoodDelivery.Common.HealthChecks;
using FoodDelivery.Common.Options;
using FoodDelivery.Constants;
using FoodDelivery.Data;
using FoodDelivery.Repositories;
using FoodDelivery.Repositories.Implementations;
using FoodDelivery.Repositories.Implements;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Implementations;
using FoodDelivery.Service.Implements;
using FoodDelivery.Service.Implements.Finance;
using FoodDelivery.Service.Implements.Modifiers;
using FoodDelivery.Service.Implements.Payment;
using FoodDelivery.Service.Implements.Search;
using FoodDelivery.Service.Implements.Shipping;
using FoodDelivery.Service.Implements.StateMachine;
using FoodDelivery.Service.Implements.Voucher;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IFinance;
using FoodDelivery.Service.Interfaces.IModifiers;
using FoodDelivery.Service.Interfaces.IPayment;
using FoodDelivery.Service.Interfaces.ISearch;
using FoodDelivery.Service.Interfaces.IShipping;
using FoodDelivery.Service.Interfaces.IVoucher;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration
    .AddJsonFile("/etc/secrets/appsettings.Production.json", optional: true, reloadOnChange: false)
    .AddEnvironmentVariables();

if (!builder.Environment.IsDevelopment())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(options =>
    {
        options.IncludeScopes = true;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
        options.UseUtcTimestamp = true;
    });
}


    builder.Services.AddControllers();
    // Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(c =>
    {
        c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
        {
            Title = "FoodDelivery API",
            Version = "v1"
        });

        c.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
            Scheme = "Bearer",
            BearerFormat = "JWT",
            In = Microsoft.OpenApi.Models.ParameterLocation.Header,
            Description = "Nhập: Bearer {your JWT token}"
        });

        c.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
        {
            {
                new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                {
                    Reference = new Microsoft.OpenApi.Models.OpenApiReference
                    {
                        Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                        Id = "Bearer"
                    }
                },
                Array.Empty<string>()
            }
        });
    });

//Cấu hình kết nối Database Postgresql
var configuration = builder.Configuration;
builder.Services.AddDbContext<FoodContext>(options =>
    options.UseNpgsql(configuration.GetConnectionString("Default"))
);

builder.Services.AddSignalR();
builder.Services.AddScoped<InitialAdminSeeder>();
//Định nghĩa chính sách CORS (hỗ trợ cấu hình động qua biến môi trường Cors__AllowedOrigins & Vercel preview)
var allowedOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "http://localhost:5173",
    "https://food-delivery-self-kappa.vercel.app"
};
var configuredOriginsRaw = configuration["Cors:AllowedOrigins"];
if (!string.IsNullOrWhiteSpace(configuredOriginsRaw))
{
    foreach (var origin in configuredOriginsRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        allowedOrigins.Add(origin.TrimEnd('/'));
}
foreach (var origin in configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>())
{
    if (!string.IsNullOrWhiteSpace(origin))
        allowedOrigins.Add(origin.Trim().TrimEnd('/'));
}
var allowVercelPreviews = configuration.GetValue("Cors:AllowVercelPreviews", true);

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReactApp", policy =>
        policy.SetIsOriginAllowed(origin =>
            {
                if (string.IsNullOrWhiteSpace(origin))
                    return false;

                var normalized = origin.Trim().TrimEnd('/');
                if (allowedOrigins.Contains(normalized))
                    return true;

                if (allowVercelPreviews && Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
                {
                    return uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)
                        && uri.Host.StartsWith("food-delivery-", StringComparison.OrdinalIgnoreCase)
                        && uri.Host.EndsWith(".vercel.app", StringComparison.OrdinalIgnoreCase);
                }

                return false;
            })
            .AllowAnyMethod()
            .AllowAnyHeader()
            .WithExposedHeaders("Content-Disposition")
            .AllowCredentials());
});

builder.Services.Configure<ShippingOptions>(builder.Configuration.GetSection(ShippingOptions.SectionName));
builder.Services.Configure<OrderAutomationOptions>(builder.Configuration.GetSection(OrderAutomationOptions.SectionName));
builder.Services.Configure<AiWebhookOptions>(builder.Configuration.GetSection(AiWebhookOptions.SectionName));
builder.Services.AddHttpClient(AiEmbeddingWebhookService.HttpClientName);
builder.Services.AddSingleton<IAiEmbeddingWebhookService, AiEmbeddingWebhookService>();
// Routing
builder.Services.AddHttpClient<OpenRouteServiceRoutingService>();
builder.Services.AddScoped<IRoutingService>(sp =>
{
    var inner = sp.GetRequiredService<OpenRouteServiceRoutingService>();
    return new CachedRoutingService(inner, sp.GetRequiredService<IMemoryCache>());
});

// Surcharges
builder.Services.AddScoped<ISurchargePipeline, SurchargePipeline>();

// Calculators
builder.Services.AddScoped<StandardShippingCalculator>();
builder.Services.AddScoped<ExpressShippingCalculator>();
builder.Services.AddScoped<IShippingCalculatorResolver, ShippingCalculatorResolver>();

// Facade
builder.Services.AddScoped<IShippingEstimationService, ShippingEstimationService>();

builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IRoleRepository, RoleRepository>();
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddScoped<IUserRoleAccessRepository, UserRoleAccessRepository>();
builder.Services.AddScoped<IWalletRepository, WalletRepository>();
builder.Services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
builder.Services.AddScoped<IAddressRepository,AddressRepository>();
builder.Services.AddScoped<ICartRepository, CartRepository>();
builder.Services.AddScoped<ICartItemRepository, CartItemRepository>();
builder.Services.AddScoped<IProductRepository, ProductRepository>();
builder.Services.AddScoped<ICategoryRepository, CategoryRepository>();
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<IRestaurantRepository,RestaurantRepository>();
builder.Services.AddScoped<IReviewRepository,ReviewRepository>();
builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
builder.Services.AddScoped<IPasswordResetOtpRepository,PasswordResetOtpRepository>();
builder.Services.AddScoped<IVoucherRepository, VoucherRepository>();
builder.Services.AddScoped<IModifierRepository, ModifierRepository>();

// Product Modifiers / Toppings (SOLID: Chain of Responsibility + Decorator + Snapshot)
builder.Services.AddScoped<IModifierValidationHandler, DuplicateOptionCheckHandler>();
builder.Services.AddScoped<IModifierValidationHandler, OptionBelongsToProductHandler>();
builder.Services.AddScoped<IModifierValidationHandler, OptionAvailabilityHandler>();
builder.Services.AddScoped<IModifierValidationHandler, GroupSelectionBoundsHandler>();
builder.Services.AddScoped<IModifierValidationChain, ModifierValidationChain>();
builder.Services.AddScoped<IProductPriceCalculator, ProductPriceCalculator>();
builder.Services.AddScoped<IProductModifierResolver, ProductModifierResolver>();
builder.Services.AddScoped<IModifierManagementService, ModifierManagementService>();

// Level 2 Product Search (SOLID: Specification + Provider Strategy + Sort Strategy)
builder.Services.AddSingleton<ISearchTextNormalizer, VietnameseSearchTextNormalizer>();
builder.Services.AddSingleton<IProductSearchTextBuilder, ProductSearchTextBuilder>();
builder.Services.AddScoped<IProductSearchTextSyncService, ProductSearchTextSyncService>();
builder.Services.AddSingleton<IProductFilterSpecification, CategoryFilterSpecification>();
builder.Services.AddSingleton<IProductFilterSpecification, RestaurantFilterSpecification>();
builder.Services.AddSingleton<IProductFilterSpecification, PriceRangeFilterSpecification>();
builder.Services.AddSingleton<IProductFilterSpecification, AvailabilityFilterSpecification>();
builder.Services.AddSingleton<IProductTextSearchStrategy, PostgresLevel2SearchStrategy>();
builder.Services.AddSingleton<IProductTextSearchStrategy, FallbackProductSearchStrategy>();
builder.Services.AddSingleton<IProductSortStrategy, RelevanceSortStrategy>();
builder.Services.AddSingleton<IProductSortStrategy, PopularSortStrategy>();
builder.Services.AddSingleton<IProductSortStrategy, PriceAscSortStrategy>();
builder.Services.AddSingleton<IProductSortStrategy, PriceDescSortStrategy>();
builder.Services.AddSingleton<IProductSortStrategy, RatingSortStrategy>();
builder.Services.AddSingleton<IProductSortStrategy, NewestSortStrategy>();
builder.Services.AddSingleton<IProductSortStrategyResolver, ProductSortStrategyResolver>();
builder.Services.AddScoped<IProductSearchService, ProductSearchService>();

builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<IUserRoleAccessService, UserRoleAccessService>();
builder.Services.AddScoped<IFileService,FileService>();
builder.Services.AddScoped<IAddressService,AddressService>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<ICartService,CartService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<IReviewService,ReviewService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IIdempotencyService, IdempotencyService>();
builder.Services.AddScoped<IWalletService, WalletService>();
builder.Services.AddScoped<IPlatformWalletRepository, PlatformWalletRepository>();
builder.Services.AddSingleton<IOrderSettlementCalculator, StandardOrderSettlementCalculator>();
builder.Services.AddScoped<IOrderPartnerSettlementStrategy, OnlinePartnerSettlementStrategy>();
builder.Services.AddScoped<IOrderPartnerSettlementStrategy, CodPartnerSettlementStrategy>();
builder.Services.AddScoped<IShipperCodPolicyService, ShipperCodPolicyService>();
builder.Services.AddScoped<IOrderSettlementService, OrderSettlementService>();
builder.Services.AddScoped<IPlatformFinanceService, PlatformFinanceService>();
builder.Services.AddScoped<IWalletTopUpService, WalletTopUpService>();
builder.Services.AddScoped<IWithdrawalService, WithdrawalService>();
builder.Services.AddScoped<IVoucherDiscountStrategy, PercentageDiscountStrategy>();
builder.Services.AddScoped<IVoucherDiscountStrategy, FixedAmountDiscountStrategy>();
builder.Services.AddScoped<IVoucherDiscountStrategy, FreeShipDiscountStrategy>();
builder.Services.AddScoped<IVoucherDiscountResolver, VoucherDiscountResolver>();
builder.Services.AddScoped<IVoucherService, VoucherService>();
builder.Services.AddScoped<IRestaurantService,RestaurantService>();
builder.Services.AddScoped<IRestaurantAnalyticsService, RestaurantAnalyticsService>();
builder.Services.AddScoped<IShipperService, ShipperService>();
builder.Services.AddScoped<IShipperRepository, ShipperRepository>();
builder.Services.AddScoped<IShipperAssignmentStrategy, NearestShipperStrategy>();
builder.Services.AddScoped<IOrderAutomationService, OrderAutomationService>();
builder.Services.AddScoped<IOrderTrackingService, OrderTrackingService>();
builder.Services.AddScoped<IOrderChatService, OrderChatService>();
builder.Services.AddHostedService<OrderAutomationBackgroundService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IEmailService,EmailService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IStaffRepository, StaffRepository>();
builder.Services.AddScoped<IStaffService, StaffService>();
builder.Services.AddScoped<IPermissionService, PermissionService>();
builder.Services.AddSingleton<IOrderStateMachine, OrderStateMachine>();

builder.Services.AddHttpContextAccessor();
builder.Services.Configure<VnpayOptions>(
    builder.Configuration.GetSection(FoodDelivery.Common.Options.VnpayOptions.SectionName));
builder.Services.AddScoped<IVnPayService, VnPayService>();
builder.Services.AddScoped<IPaymentGateway, CashPaymentGateway>();
builder.Services.AddScoped<IPaymentGateway, VnPayPaymentGateway>();
builder.Services.AddScoped<IPaymentGateway, WalletPaymentGateway>();
builder.Services.AddScoped<IPaymentGatewayResolver, PaymentGatewayResolver>();

builder.Services.AddMemoryCache();

// Đăng ký các dịch vụ liên quan đến Authorization
builder.Services.AddScoped<IAuthorizationHandler, PermissionHandler>(); // Đăng ký PermissionHandler để xử lý các yêu cầu về quyền
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>(); // Đăng ký PermissionPolicyProvider để tạo chính sách động dựa trên tên quyền
builder.Services.AddAuthorization();
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, CustomAuthorizationMiddlewareResultHandler>(); // Đăng ký CustomAuthorizationMiddlewareResultHandler để trả về lỗi 403 chuẩn hóa khi bị từ chối truy cập

builder.Services.AddExceptionHandler<GlobalExceptionHandler>(); // Đăng ký GlobalExceptionHandler để xử lý lỗi toàn cục
builder.Services.AddProblemDetails(); // Đăng ký ProblemDetails để trả về lỗi chuẩn hóa
builder.Services.AddHealthChecks()
    .AddCheck<PostgresDatabaseHealthCheck>(
        name: "postgresql",
        failureStatus: HealthStatus.Unhealthy,
        tags: new[] { "ready" });

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy(RateLimitPolicies.AuthLogin, httpContext =>
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: $"{RateLimitPolicies.AuthLogin}:{RateLimitPolicies.ResolveClientIp(httpContext)}",
            factory: _ => RateLimitPolicies.CreateSlidingWindowOptions(RateLimitPolicies.AuthLoginPermitLimit)));

    options.AddPolicy(RateLimitPolicies.AuthRegister, httpContext =>
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: $"{RateLimitPolicies.AuthRegister}:{RateLimitPolicies.ResolveClientIp(httpContext)}",
            factory: _ => RateLimitPolicies.CreateSlidingWindowOptions(RateLimitPolicies.AuthRegisterPermitLimit)));

    options.AddPolicy(RateLimitPolicies.AuthOtp, httpContext =>
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: $"{RateLimitPolicies.AuthOtp}:{RateLimitPolicies.ResolveClientIp(httpContext)}",
            factory: _ => RateLimitPolicies.CreateSlidingWindowOptions(RateLimitPolicies.AuthOtpPermitLimit)));

    options.OnRejected = async (context, cancellationToken) =>
    {
        var retryAfterSeconds = RateLimitPolicies.WindowMinutes * 60;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
            && retryAfter > TimeSpan.Zero)
        {
            retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
        }

        context.HttpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.ContentType = "application/json; charset=utf-8";

        var payload = Result.Failure(
            "RATE_LIMITED",
            $"Bạn gửi yêu cầu quá nhanh. Vui lòng thử lại sau {retryAfterSeconds} giây.",
            StatusCodes.Status429TooManyRequests);

        var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        await context.HttpContext.Response.WriteAsJsonAsync(payload, jsonOptions, cancellationToken);
    };
});
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(option =>
{
    option.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var requestPath = context.HttpContext.Request.Path;
            if (!string.IsNullOrEmpty(accessToken)
                && requestPath.StartsWithSegments("/notificationHub"))
            {
                context.Token = accessToken;
            }

            return Task.CompletedTask;
        },
        OnTokenValidated = async context =>
        {
            var userIdClaim = context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? context.Principal?.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId) || context.Principal?.Identity is not System.Security.Claims.ClaimsIdentity identity)
            {
                context.Fail("Token không chứa mã người dùng hợp lệ.");
                return;
            }

            var businessRoleClaims = identity.FindAll(identity.RoleClaimType)
                .Where(roleClaim => roleClaim.Value.Equals("Shipper", StringComparison.OrdinalIgnoreCase)
                    || roleClaim.Value.Equals("RestaurantOwner", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (businessRoleClaims.Count == 0)
                return;

            await using var scope = context.HttpContext.RequestServices.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<FoodContext>();
            var activeRoles = await dbContext.UserRoles
                .Where(userRole => userRole.UserId == userId
                    && (userRole.RoleId == FoodDelivery.Constants.RoleIds.Shipper
                        || userRole.RoleId == FoodDelivery.Constants.RoleIds.RestaurantOwner))
                .Select(userRole => userRole.Role.Name)
                .ToListAsync(context.HttpContext.RequestAborted);
            foreach (var roleClaim in businessRoleClaims)
            {
                if (!activeRoles.Contains(roleClaim.Value, StringComparer.OrdinalIgnoreCase))
                    identity.RemoveClaim(roleClaim);
            }
        },
        OnChallenge = async context =>
        {
            context.HandleResponse();
            context.Response.ContentType = "application/json";
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            var result = Result.Failure("UNAUTHORIZED", "Yêu cầu xác thực.");
            var jsonOptions = new JsonSerializerOptions{PropertyNamingPolicy = JsonNamingPolicy.CamelCase};
            var jsonString = JsonSerializer.Serialize(result,jsonOptions);
            await context.Response.WriteAsync(jsonString);  
        }
    };
        var jwtSigningKey = ProductionSecurityGuard.ResolveTokenSecretKey(
            configuration["TokenSecretKey"],
            builder.Environment.IsDevelopment(),
            EF.IsDesignTime);

        option.TokenValidationParameters = new TokenValidationParameters
        {
            // 1. Xác minh Khóa Bí mật (Khóa quan trọng nhất!)
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSigningKey)),

            // 2. Xác minh Issuer và Audience
            ValidateIssuer = true,
            ValidIssuer = "foodApi",

            ValidateAudience = true,
            ValidAudience = "foodApi",
            
            // 3. Xác minh Thời gian sống (hết hạn)
            ValidateLifetime = true,
        };
    });


    var app = builder.Build();

    if (!EF.IsDesignTime)
    {
        ProductionSecurityGuard.ResolveTokenSecretKey(
            configuration["TokenSecretKey"],
            app.Environment.IsDevelopment(),
            isDesignTime: false);

        await using var scope = app.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<FoodContext>();
        if (dbContext.Database.IsRelational())
        {
            await dbContext.Database.MigrateAsync();
        }

        var initialAdminSeeder = scope.ServiceProvider.GetRequiredService<InitialAdminSeeder>();
        await initialAdminSeeder.SeedAsync();
    }

    app.UseForwardedHeaders();

    app.Use(async (context, next) =>
    {
        using var scope = app.Logger.BeginScope(new Dictionary<string, object?>
        {
            ["TraceId"] = context.TraceIdentifier,
            ["RequestMethod"] = context.Request.Method,
            ["RequestPath"] = context.Request.Path.Value
        });
        await next();
    });

    app.Use(async (context, next) =>
    {
        context.Response.OnStarting(() =>
        {
            ProductionSecurityGuard.ApplySecurityHeaders(context.Response.Headers);
            return Task.CompletedTask;
        });
        await next();
    });

    // Chỉ bật Swagger ở môi trường Development để tránh lộ bề mặt API trên Production
    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI(c =>
        {
            c.SwaggerEndpoint("/swagger/v1/swagger.json", "FoodDelivery API v1");
            c.RoutePrefix = "swagger";
        });
    }

    app.UseExceptionHandler(); // Sử dụng middleware xử lý lỗi toàn cục
    if (app.Environment.IsDevelopment())
    {
        app.UseHttpsRedirection();
    }
    else
    {
        app.UseHsts();
    }

    var webRootPath = string.IsNullOrWhiteSpace(app.Environment.WebRootPath)
        ? Path.Combine(app.Environment.ContentRootPath, "wwwroot")
        : app.Environment.WebRootPath;
    Directory.CreateDirectory(webRootPath);
    app.UseStaticFiles();

    var persistentUploadsRoot = configuration["Storage:UploadsRootPath"]?.Trim();
    if (!string.IsNullOrWhiteSpace(persistentUploadsRoot))
    {
        Directory.CreateDirectory(persistentUploadsRoot);
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(persistentUploadsRoot),
            RequestPath = "/uploads"
        });
    }
    app.UseRouting();
    //Kích hoạt CORS (Phải đặt trước UseRateLimiter và UseAuthorization)
    app.UseCors("AllowReactApp");
    app.UseRateLimiter();
    app.UseAuthentication(); //Kiểm tra bạn là ai 
    app.UseAuthorization();// Kiểm tra bạn có quyền truy cập gì
    app.MapControllers();// Kết nối các đường dẫn (Route) tới Controller
    app.MapHealthChecks("/health/live", new HealthCheckOptions
    {
        Predicate = _ => false,
        ResponseWriter = HealthCheckResponseWriter.WriteJsonAsync
    }).AllowAnonymous();
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("ready"),
        ResultStatusCodes =
        {
            [HealthStatus.Healthy] = StatusCodes.Status200OK,
            [HealthStatus.Degraded] = StatusCodes.Status200OK,
            [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
        },
        ResponseWriter = HealthCheckResponseWriter.WriteJsonAsync
    }).AllowAnonymous();
    // Map Hub cho SignalR
    app.MapHub<NotificationHub>("/notificationHub");
    app.Run();
