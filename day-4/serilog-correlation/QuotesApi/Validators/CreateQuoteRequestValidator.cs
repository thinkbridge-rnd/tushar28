using System.ComponentModel.DataAnnotations;
using QuotesApi.DTOs;

namespace QuotesApi.Validators;

/// <summary>
/// Runs the data-annotation rules on a CreateQuoteRequest and groups
/// the failures by field, in the shape Results.ValidationProblem expects.
/// An empty dictionary means the request is valid.
/// </summary>
public static class CreateQuoteRequestValidator
{
    public static Dictionary<string, string[]> Validate(
        CreateQuoteRequest request)
    {
        var validationResults = new List<ValidationResult>();

        Validator.TryValidateObject(
            request,
            new ValidationContext(request),
            validationResults,
            validateAllProperties: true);

        return validationResults
            .GroupBy(e => e.MemberNames.FirstOrDefault() ?? "")
            .ToDictionary(
                group => group.Key,
                group => group.Select(
                    e => e.ErrorMessage ?? "Invalid value"
                ).ToArray());
    }
}
