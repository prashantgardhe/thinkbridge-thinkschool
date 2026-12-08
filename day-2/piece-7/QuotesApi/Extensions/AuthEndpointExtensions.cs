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
            RefreshTokenService refreshTokens,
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
            var refreshToken = await refreshTokens.IssueAsync(user.Id, cancellationToken);
            return Results.Ok(new LoginResponse(
                accessToken.Token,
                refreshToken,
                accessToken.ExpiresInSeconds));
        })
        .AllowAnonymous()
        .WithName("Login")
        .Produces<LoginResponse>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesValidationProblem();

        group.MapPost("/refresh", async (
            RefreshTokenRequest request,
            RefreshTokenService refreshTokens,
            JwtTokenService tokens,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.RefreshToken))
                return RefreshTokenRequired();

            var rotated = await refreshTokens.RotateAsync(request.RefreshToken, cancellationToken);

            // One message for every failure (unknown, expired, revoked, reused).
            if (rotated is null)
                return Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "Invalid or expired refresh token.");

            var accessToken = tokens.CreateAccessToken(rotated.User);
            return Results.Ok(new LoginResponse(
                accessToken.Token,
                rotated.RefreshToken,
                accessToken.ExpiresInSeconds));
        })
        .AllowAnonymous()
        .WithName("RefreshToken")
        .Produces<LoginResponse>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesValidationProblem();

        group.MapPost("/logout", async (
            RefreshTokenRequest request,
            RefreshTokenService refreshTokens,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.RefreshToken))
                return RefreshTokenRequired();

            // Always 204, even for unknown or already-revoked tokens: the response
            // must not reveal whether a token exists.
            await refreshTokens.RevokeAsync(request.RefreshToken, cancellationToken);
            return Results.NoContent();
        })
        .AllowAnonymous()
        .WithName("Logout")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesValidationProblem();

        return endpoints;
    }

    private static IResult RefreshTokenRequired() =>
        Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["refresh_token"] = ["Refresh token is required."]
        });
}
