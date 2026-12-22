using System.Net;
using System.Text;
using FoodDelivery.DTOs;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Implementations;
using FoodDelivery.Repositories.Implements;
using FoodDelivery.Service.Implementations;
using FoodDelivery.Service.Interfaces;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace FoodDelivery.Tests;

public class EmailAndPasswordResetTests
{
    [Fact]
    public async Task EmailServiceUsesAppsScriptWebhookWhenConfiguredAndValidatesJsonOk()
    {
        HttpRequestMessage? capturedRequest = null;
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(async req =>
        {
            capturedRequest = req;
            capturedBody = await req.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"ok\":true}", Encoding.UTF8, "application/json")
            };
        });

        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler));

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:AppsScriptUrl"] = "https://script.google.com/macros/s/test-deploy/exec",
                ["Email:AppsScriptSecret"] = "my-secret-token",
                ["Email:FromName"] = "EatRush Support"
            })
            .Build();

        var service = new EmailService(config, factory.Object, NullLogger<EmailService>.Instance);
        await service.SendOtpEmailAsync("user@example.com", "987654");

        Assert.NotNull(capturedRequest);
        Assert.Equal("https://script.google.com/macros/s/test-deploy/exec", capturedRequest!.RequestUri!.ToString());
        Assert.Contains("my-secret-token", capturedBody);
        Assert.Contains("987654", capturedBody);
        Assert.Contains("user@example.com", capturedBody);
    }

    [Fact]
    public async Task EmailServiceThrowsWhenAppsScriptReturnsHtmlOrErrorJson()
    {
        var handler = new StubHttpMessageHandler(_ =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html><body>Sign in</body></html>", Encoding.UTF8, "text/html")
            }));

        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler));

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:AppsScriptUrl"] = "https://script.google.com/macros/s/test-deploy/exec",
                ["Email:AppsScriptSecret"] = "my-secret-token"
            })
            .Build();

        var service = new EmailService(config, factory.Object, NullLogger<EmailService>.Instance);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SendOtpEmailAsync("user@example.com", "123456"));
    }

    [Fact]
    public async Task EmailServiceThrowsWhenNoProviderConfiguredInsteadOfSilentlySucceeding()
    {
        var factory = new Mock<IHttpClientFactory>();
        var config = new ConfigurationBuilder().Build();
        var service = new EmailService(config, factory.Object, NullLogger<EmailService>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SendOtpEmailAsync("user@example.com", "123456"));
    }

    [Fact]
    public async Task SendOtpAndResetPasswordSupportCaseInsensitiveEmailTrimmedOtpAndCooldown()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = "Test User",
            Email = "customer@example.com",
            Phone = "0905123456",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        context.Users.Add(user);
        await context.SaveChangesAsync();

        string? sentOtp = null;
        var emailMock = new Mock<IEmailService>();
        emailMock.Setup(e => e.SendOtpEmailAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Callback<string, string>((_, otp) => sentOtp = otp)
            .Returns(Task.CompletedTask);

        var authService = CreateAuthService(context, emailMock.Object);

        // Uppercase + trailing space should still find account
        var firstSend = await authService.SendOtpAsync(new SendOtpRequest { Email = "  Customer@Example.COM " });
        Assert.True(firstSend.IsSuccess);
        Assert.NotNull(sentOtp);
        Assert.Equal(6, sentOtp!.Length);

        // Immediate second request hits 60s cooldown
        var cooldownSend = await authService.SendOtpAsync(new SendOtpRequest { Email = "customer@example.com" });
        Assert.False(cooldownSend.IsSuccess);
        Assert.Equal("OTP_COOLDOWN", cooldownSend.ErrorCode);

        // Short password rejected
        var shortPwd = await authService.ResetPasswordAsync("customer@example.com", sentOtp, "123");
        Assert.False(shortPwd.IsSuccess);
        Assert.Equal("PASSWORD_INVALID", shortPwd.ErrorCode);

        // Trimmed OTP + mixed-case email succeeds
        var reset = await authService.ResetPasswordAsync("  CUSTOMER@example.com ", $"  {sentOtp}  ", "NewPass@123");
        Assert.True(reset.IsSuccess);
        Assert.Empty(await context.PasswordResetOtp.ToListAsync());
    }

    [Fact]
    public async Task SendOtpCleansUpRecordWhenEmailSendingFailsSoUserCanRetryImmediately()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        context.Users.Add(new User
        {
            Id = Guid.NewGuid(),
            FullName = "Retry User",
            Email = "retry@example.com",
            Phone = "0905123457",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var emailMock = new Mock<IEmailService>();
        emailMock.Setup(e => e.SendOtpEmailAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("SMTP blocked"));

        var authService = CreateAuthService(context, emailMock.Object);
        var result = await authService.SendOtpAsync(new SendOtpRequest { Email = "retry@example.com" });

        Assert.False(result.IsSuccess);
        Assert.Equal("EMAIL_SERVICE_ERROR", result.ErrorCode);
        Assert.Equal(503, result.StatusCode);
        Assert.Empty(await context.PasswordResetOtp.ToListAsync());
    }

    private static AuthService CreateAuthService(FoodContext context, IEmailService emailService)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TokenSecretKey"] = "test_secret_key_for_unit_tests_at_least_32_chars"
            })
            .Build();

        return new AuthService(
            new UserRepository(context),
            new RefreshTokenRepository(context),
            new RoleRepository(context),
            new UnitOfWork(context),
            config,
            emailService,
            new PasswordResetOtpRepository(context),
            NullLogger<AuthService>.Instance);
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _handler;

        public StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _handler(request);
    }
}
