using System.Linq.Expressions;
using QuotesApi.Models;

namespace QuotesApi.Data;

/// <summary>
/// Search that ignores capitals, spaces and punctuation: "dream dream" finds "Dream, dream, dream."
/// Runs in the database, over the author and the text of every quote.
/// </summary>
public static class QuoteSearch
{
    public const int MaxLength = 100;

    /// <summary>Removed from both sides, so what the user typed and what is stored stay comparable.</summary>
    private const string Ignored = " ,.;:!?'\"-()‘’“”–—…";

    public static IQueryable<Quote> Matching(this IQueryable<Quote> quotes, string? search)
    {
        var term = string.Concat((search ?? "").Where(c => !Ignored.Contains(c) && !char.IsWhiteSpace(c))).ToLowerInvariant();
        if (term.Length == 0) return quotes;

        // Author on both sides, so "kalam dream" and "goal is reached swami" both match.
        Expression<Func<Quote, string>> searchable = q => q.Author + q.Text + q.Author;

        // searchable.Replace(",", "").Replace(" ", "")... : EF Core turns each into SQL REPLACE.
        var replace = typeof(string).GetMethod(nameof(string.Replace), [typeof(string), typeof(string)])!;
        var body = Ignored.Aggregate(searchable.Body, (text, c) =>
            Expression.Call(text, replace, Expression.Constant(c.ToString()), Expression.Constant("")));
        body = Expression.Call(body, typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!);

        // Through a captured variable, so the term is sent as a SQL parameter.
        Expression<Func<string>> parameter = () => term;
        body = Expression.Call(body, typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!, parameter.Body);

        return quotes.Where(Expression.Lambda<Func<Quote, bool>>(body, searchable.Parameters));
    }
}
