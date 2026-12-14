# Day 7 — Set operations from a spec

**Exercise:** using the schema, answer three questions with UNION, INTERSECT
or EXCEPT where appropriate:

1. Authors with quotes but no tags.
2. Authors in both the 'classic' and 'modern' sets.
3. The combined distinct tag list across two categories.

Paste the three queries and their results, and note which set operator you
used for each and why.

| Deliverable | Where |
| --- | --- |
| Q1: authors with quotes but no tags | [Q1 (EXCEPT)](#q1-authors-with-quotes-but-no-tags--except) |
| Q2: authors in both sets | [Q2 (INTERSECT)](#q2-authors-in-both-classic-and-modern--intersect) |
| Q3: combined distinct tags | [Q3 (UNION)](#q3-combined-distinct-tags-across-two-categories--union) |
| All three queries | [set-operations.sql](set-operations.sql) |
| Schema and seed data | [seed-tags-and-sets.sql](seed-tags-and-sets.sql) |

## Summary

| Question | Operator | Why |
| --- | --- | --- |
| Q1. Authors with quotes but no tags | `EXCEPT` | "In A but not in B": all authors, minus authors who have at least one tagged quote. |
| Q2. Authors in both sets | `INTERSECT` | "In A and in B": authors in the classic set that also appear in the modern set. |
| Q3. Combined distinct tags | `UNION` | "In A or B, once each": `UNION` removes duplicates, whereas `UNION ALL` would keep them. |

## Schema

**Database:** Azure SQL `quotesdb`. The Quotes API's tables (`dbo`, managed by
the EF Core migration `20261209124118_InitialCreate`) have no tags,
categories or author sets. So
[seed-tags-and-sets.sql](seed-tags-and-sets.sql) adds them in a separate
`practice` schema. EF Core manages only the `dbo` tables in its model, so
these tables never clash with the API's migrations.

| Table | Columns | Notes |
| --- | --- | --- |
| `dbo.Quotes` | Id, Text, Author, CreatedAt, OwnerId | Existing table: 26 quotes, 12 authors |
| `practice.Tags` | Id, Name (unique) | 26 tags |
| `practice.QuoteTags` | QuoteId → Quotes, TagId → Tags | Many-to-many link, 40 rows |
| `practice.QuoteCategories` | QuoteId → Quotes, Category | One category per quote: Inspiration, Philosophy, Nation or Business |
| `practice.AuthorSets` | SetName ('classic' or 'modern'), Author | 14 rows. An author can be in both sets |

The foreign keys to `dbo.Quotes` use `ON DELETE CASCADE`, so deleting a quote
through the API is never blocked.

## Q1. Authors with quotes but no tags — EXCEPT

```sql
SELECT q.[Author]
FROM [dbo].[Quotes] AS q
EXCEPT
SELECT q.[Author]
FROM [dbo].[Quotes] AS q
INNER JOIN [practice].[QuoteTags] AS qt ON qt.[QuoteId] = q.[Id]
ORDER BY [Author];
```

| Author |
| --- |
| Lal Bahadur Shastri |
| Ratan Tata |
| Subhas Chandra Bose |

**Why EXCEPT:** the question is a difference between two sets: every author
with a quote, minus every author with a tagged quote. `EXCEPT` also returns
distinct rows, so an author with several untagged quotes appears only once
without needing `DISTINCT`.

**The edge case it gets right:** Rabindranath Tagore has one untagged quote
("Let your life lightly dance…") but two tagged ones, so he is correctly left
out. A plain `LEFT JOIN … WHERE qt.QuoteId IS NULL` works at the quote level,
so it would have wrongly listed him.

## Q2. Authors in both 'classic' and 'modern' — INTERSECT

```sql
SELECT s.[Author]
FROM [practice].[AuthorSets] AS s
WHERE s.[SetName] = N'classic'
INTERSECT
SELECT s.[Author]
FROM [practice].[AuthorSets] AS s
WHERE s.[SetName] = N'modern'
ORDER BY [Author];
```

| Author |
| --- |
| B. R. Ambedkar |
| Jawaharlal Nehru |

**Why INTERSECT:** "in both" is the overlap between two sets, which is exactly
what `INTERSECT` returns. Both sides come from the same table, so a single
`WHERE SetName = 'classic' AND SetName = 'modern'` could never match. You
would need a self-join or `GROUP BY … HAVING COUNT(DISTINCT SetName) = 2`
instead, and `INTERSECT` reads the same way as the question.

The sets: classic is the freedom-movement era (Vivekananda, Tagore, Gandhi,
Bhagat Singh, Bose, Patel, Nehru, Ambedkar). Modern is post-independence
public life (Nehru, Ambedkar, Shastri, Vajpayee, Kalam, Ratan Tata). Nehru
and Ambedkar span both.

## Q3. Combined distinct tags across two categories — UNION

```sql
SELECT t.[Name] AS Tag
FROM [practice].[Tags] AS t
INNER JOIN [practice].[QuoteTags]       AS qt ON qt.[TagId]   = t.[Id]
INNER JOIN [practice].[QuoteCategories] AS qc ON qc.[QuoteId] = qt.[QuoteId]
WHERE qc.[Category] = N'Inspiration'
UNION
SELECT t.[Name]
FROM [practice].[Tags] AS t
INNER JOIN [practice].[QuoteTags]       AS qt ON qt.[TagId]   = t.[Id]
INNER JOIN [practice].[QuoteCategories] AS qc ON qc.[QuoteId] = qt.[QuoteId]
WHERE qc.[Category] = N'Philosophy'
ORDER BY Tag;
```

19 rows:

```
Tag
-----------
action
change
dreams
education
equanimity
excellence
faith
focus
forgiveness
free-will
hard-work
hope
opportunity
persistence
self-belief
strength
success
willpower
wisdom
```

**Why UNION and not UNION ALL:** the question asks for a *distinct* list.
`action`, `education` and `faith` are used in both categories, and several
tags appear on more than one quote within a category. `UNION ALL` returns 30
rows with those repeats. `UNION` removes the duplicates and returns 19.
