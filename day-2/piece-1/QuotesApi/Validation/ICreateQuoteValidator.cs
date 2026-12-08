using QuotesApi.Contracts;

namespace QuotesApi.Validation;

public interface ICreateQuoteValidator
{
    /// <summary>Returns field errors; an empty dictionary means the request is valid.</summary>
    Dictionary<string, string[]> Validate(CreateQuoteRequest request);
}
