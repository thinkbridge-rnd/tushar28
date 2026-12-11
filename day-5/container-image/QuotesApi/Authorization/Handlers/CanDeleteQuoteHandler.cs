using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using QuotesApi.Authorization.Requirements;
using QuotesApi.Repositories;

namespace QuotesApi.Authorization.Handlers;

public class CanDeleteQuoteHandler
    : AuthorizationHandler<CanDeleteQuoteRequirement, int>
{
    private readonly IQuoteRepository _repository;

    public CanDeleteQuoteHandler(IQuoteRepository repository)
    {
        _repository = repository;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        CanDeleteQuoteRequirement requirement,
        int quoteId)
    {
        var userId = context.User.FindFirstValue(
            "http://schemas.microsoft.com/identity/claims/objectidentifier");

        if (string.IsNullOrEmpty(userId))
            return;

        var quote = await _repository.GetByIdAsync(
            quoteId,
            CancellationToken.None);

        if (quote != null && quote.OwnerId == userId)
        {
            context.Succeed(requirement);
        }
    }
}