using System.ComponentModel.DataAnnotations;
using QuotesApi.DTOs;

namespace QuotesApi.Validators;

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
