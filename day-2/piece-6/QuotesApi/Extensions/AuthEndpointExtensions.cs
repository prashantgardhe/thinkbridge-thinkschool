using QuotesApi.Auth;
using QuotesApi.Contracts;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

public static class AuthEndpointExtensions
{
    private static readonly Lazy<string> DummyPasswordHash =
        new(() => BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString()));

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/auth").WithTags("Auth");

        group.MapPost("/login", async (
            LoginRequest request,
            IUserRepository users,
            JwtTokenService tokens,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["credentials"] = ["Email and password are required."]
                });

            var user = await users.GetByEmailAsync(request.Email, cancellationToken);
            var passwordValid = BCrypt.Net.BCrypt.Verify(
                request.Password, user?.PasswordHash ?? DummyPasswordHash.Value);

            if (user is null || !passwordValid)
                return Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "Invalid email or password.");

            var accessToken = tokens.CreateAccessToken(user);
            return Results.Ok(new LoginResponse(
                accessToken.Token,
                JwtTokenService.CreateRefreshToken(),
                accessToken.ExpiresInSeconds));
        })
        .AllowAnonymous()
        .WithName("Login")
        .Produces<LoginResponse>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesValidationProblem();

        return endpoints;
    }
}
