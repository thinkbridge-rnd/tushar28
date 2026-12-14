-- Day 7: three business questions answered with set operators.

-- Q1. Which authors have quotes but no tags?  (EXCEPT)
SELECT q.[Author]
FROM [dbo].[Quotes] AS q
EXCEPT
SELECT q.[Author]
FROM [dbo].[Quotes] AS q
INNER JOIN [practice].[QuoteTags] AS qt ON qt.[QuoteId] = q.[Id]
ORDER BY [Author];

-- Q2. Which authors are in both the 'classic' and the 'modern' set?  (INTERSECT)
SELECT s.[Author]
FROM [practice].[AuthorSets] AS s
WHERE s.[SetName] = N'classic'
INTERSECT
SELECT s.[Author]
FROM [practice].[AuthorSets] AS s
WHERE s.[SetName] = N'modern'
ORDER BY [Author];

-- Q3. Combined distinct list of tags used in the 'Inspiration' and 'Philosophy' categories.  (UNION)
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
