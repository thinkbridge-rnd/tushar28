namespace QuotesApi.Domain;

/// <summary>
/// A business-rule violation reported by a domain entity.
/// Field names the input that broke the rule, so the API can
/// map the error to a ValidationProblem entry.
/// </summary>
public sealed record DomainError(string Field, string Message);
