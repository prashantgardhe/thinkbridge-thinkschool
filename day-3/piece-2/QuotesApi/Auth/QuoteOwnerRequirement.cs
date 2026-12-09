using Microsoft.AspNetCore.Authorization;

namespace QuotesApi.Auth;

// "The caller may delete this quote": a rule that no claim can express, because it depends
// on data (who created the quote). Two handlers can satisfy it; either one is enough:
// QuoteOwnerHandler (the caller created the quote) and QuoteModeratorHandler (the caller is a moderator).
public sealed class QuoteOwnerRequirement : IAuthorizationRequirement;
