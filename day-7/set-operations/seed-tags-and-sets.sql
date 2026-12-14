-- Day 7 set operations: practice tables + seed data.
--
-- The Quotes API schema (dbo, managed by EF Core migrations) has no tags,
-- categories or author sets, so this script adds them in a separate
-- [practice] schema. EF Core only manages the dbo tables in its model, so
-- these tables never clash with MigrateAsync() or a future migration.
--
-- Safe to re-run: tables are created only if missing, rows only if absent.
-- Quotes are matched by the start of their text, not by Id.
-- Needs the 26 quotes from day-7/joins-and-ctes and day-7/window-functions.
-- Uses GO batch separators: run it in SSMS, sqlcmd or the VS Code mssql extension.

IF SCHEMA_ID(N'practice') IS NULL
    EXEC (N'CREATE SCHEMA [practice]');
GO

IF OBJECT_ID(N'[practice].[Tags]') IS NULL
CREATE TABLE [practice].[Tags] (
    [Id]   int IDENTITY NOT NULL,
    [Name] nvarchar(50) NOT NULL,
    CONSTRAINT [PK_Tags] PRIMARY KEY ([Id]),
    CONSTRAINT [UQ_Tags_Name] UNIQUE ([Name])
);

-- many-to-many: a quote can have several tags, a tag can be on several quotes
IF OBJECT_ID(N'[practice].[QuoteTags]') IS NULL
CREATE TABLE [practice].[QuoteTags] (
    [QuoteId] int NOT NULL,
    [TagId]   int NOT NULL,
    CONSTRAINT [PK_QuoteTags] PRIMARY KEY ([QuoteId], [TagId]),
    -- cascade so deleting a quote through the API is never blocked
    CONSTRAINT [FK_QuoteTags_Quotes] FOREIGN KEY ([QuoteId])
        REFERENCES [dbo].[Quotes] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_QuoteTags_Tags] FOREIGN KEY ([TagId])
        REFERENCES [practice].[Tags] ([Id]) ON DELETE CASCADE
);

-- one category per quote
IF OBJECT_ID(N'[practice].[QuoteCategories]') IS NULL
CREATE TABLE [practice].[QuoteCategories] (
    [QuoteId]  int          NOT NULL,
    [Category] nvarchar(30) NOT NULL,
    CONSTRAINT [PK_QuoteCategories] PRIMARY KEY ([QuoteId]),
    CONSTRAINT [FK_QuoteCategories_Quotes] FOREIGN KEY ([QuoteId])
        REFERENCES [dbo].[Quotes] ([Id]) ON DELETE CASCADE
);

-- named author sets ('classic', 'modern'); an author can be in both
IF OBJECT_ID(N'[practice].[AuthorSets]') IS NULL
CREATE TABLE [practice].[AuthorSets] (
    [SetName] nvarchar(20)  NOT NULL,
    [Author]  nvarchar(200) NOT NULL,
    CONSTRAINT [PK_AuthorSets] PRIMARY KEY ([SetName], [Author]),
    CONSTRAINT [CK_AuthorSets_SetName] CHECK ([SetName] IN (N'classic', N'modern'))
);
GO

-- Quote -> tags. Bose, Ratan Tata and Shastri are deliberately left untagged.
-- Tagore has one untagged quote but two tagged ones, so he must NOT come
-- back as "an author with no tags".
DECLARE @QuoteTags TABLE ([TextStart] nvarchar(60), [Tag] nvarchar(50));
INSERT INTO @QuoteTags VALUES
    (N'Dream, dream, dream',                N'dreams'),
    (N'Dream, dream, dream',                N'action'),
    (N'If you want to shine like a sun',    N'hard-work'),
    (N'If you want to shine like a sun',    N'self-belief'),
    (N'You have to dream before',           N'dreams'),
    (N'Excellence is a continuous process', N'excellence'),
    (N'Excellence is a continuous process', N'persistence'),
    (N'All of us do not have equal talent', N'opportunity'),
    (N'All of us do not have equal talent', N'education'),
    (N'Don''t take rest after your first',  N'persistence'),
    (N'Don''t take rest after your first',  N'success'),
    (N'You can change friends',             N'diplomacy'),
    (N'You can change friends',             N'peace'),
    (N'Victory and defeat',                 N'equanimity'),
    (N'Victory and defeat',                 N'success'),
    (N'Global interdependence',             N'diplomacy'),
    (N'Global interdependence',             N'economy'),
    (N'Be the change',                      N'change'),
    (N'Be the change',                      N'action'),
    (N'The weak can never forgive',         N'forgiveness'),
    (N'The weak can never forgive',         N'strength'),
    (N'Strength does not come from',        N'strength'),
    (N'Strength does not come from',        N'willpower'),
    (N'Arise, awake',                       N'persistence'),
    (N'Arise, awake',                       N'self-belief'),
    (N'Take up one idea',                   N'focus'),
    (N'You cannot believe in God',          N'self-belief'),
    (N'You cannot believe in God',          N'faith'),
    (N'You can''t cross the sea',           N'action'),
    (N'Faith is the bird',                  N'faith'),
    (N'Faith is the bird',                  N'hope'),
    (N'A moment comes',                     N'freedom'),
    (N'A moment comes',                     N'nation'),
    (N'Life is like a game of cards',       N'free-will'),
    (N'They may kill me',                   N'courage'),
    (N'They may kill me',                   N'freedom'),
    (N'Cultivation of mind',                N'education'),
    (N'Cultivation of mind',                N'wisdom'),
    (N'Every citizen of India',             N'nation'),
    (N'Every citizen of India',             N'duty');

INSERT INTO [practice].[Tags] ([Name])
SELECT DISTINCT v.[Tag]
FROM @QuoteTags AS v
WHERE NOT EXISTS (SELECT 1 FROM [practice].[Tags] AS t WHERE t.[Name] = v.[Tag]);

INSERT INTO [practice].[QuoteTags] ([QuoteId], [TagId])
SELECT q.[Id], t.[Id]
FROM @QuoteTags AS v
INNER JOIN [dbo].[Quotes]    AS q ON q.[Text] LIKE v.[TextStart] + N'%'
INNER JOIN [practice].[Tags] AS t ON t.[Name] = v.[Tag]
WHERE NOT EXISTS (
    SELECT 1 FROM [practice].[QuoteTags] AS qt
    WHERE qt.[QuoteId] = q.[Id] AND qt.[TagId] = t.[Id]
);

-- Quote -> category
INSERT INTO [practice].[QuoteCategories] ([QuoteId], [Category])
SELECT q.[Id], v.[Category]
FROM (VALUES
    (N'Dream, dream, dream',                N'Inspiration'),
    (N'If you want to shine like a sun',    N'Inspiration'),
    (N'You have to dream before',           N'Inspiration'),
    (N'Excellence is a continuous process', N'Inspiration'),
    (N'All of us do not have equal talent', N'Inspiration'),
    (N'Don''t take rest after your first',  N'Inspiration'),
    (N'Victory and defeat',                 N'Inspiration'),
    (N'Arise, awake',                       N'Inspiration'),
    (N'You cannot believe in God',          N'Inspiration'),
    (N'You can''t cross the sea',           N'Inspiration'),
    (N'Take up one idea',                   N'Philosophy'),
    (N'Faith is the bird',                  N'Philosophy'),
    (N'Let your life lightly dance',        N'Philosophy'),
    (N'Life is like a game of cards',       N'Philosophy'),
    (N'Be the change',                      N'Philosophy'),
    (N'The weak can never forgive',         N'Philosophy'),
    (N'Strength does not come from',        N'Philosophy'),
    (N'Cultivation of mind',                N'Philosophy'),
    (N'A moment comes',                     N'Nation'),
    (N'They may kill me',                   N'Nation'),
    (N'Give me blood',                      N'Nation'),
    (N'Every citizen of India',             N'Nation'),
    (N'Jai Jawan, Jai Kisan',               N'Nation'),
    (N'You can change friends',             N'Nation'),
    (N'Global interdependence',             N'Nation'),
    (N'I don''t believe in taking right',   N'Business')
) AS v([TextStart], [Category])
INNER JOIN [dbo].[Quotes] AS q ON q.[Text] LIKE v.[TextStart] + N'%'
WHERE NOT EXISTS (SELECT 1 FROM [practice].[QuoteCategories] AS qc WHERE qc.[QuoteId] = q.[Id]);

-- Author sets. 'classic' = voices of the freedom movement and earlier;
-- 'modern' = public life after independence. Nehru and Ambedkar span both.
INSERT INTO [practice].[AuthorSets] ([SetName], [Author])
SELECT v.[SetName], v.[Author]
FROM (VALUES
    (N'classic', N'Swami Vivekananda'),
    (N'classic', N'Rabindranath Tagore'),
    (N'classic', N'Mahatma Gandhi'),
    (N'classic', N'Bhagat Singh'),
    (N'classic', N'Subhas Chandra Bose'),
    (N'classic', N'Sardar Vallabhbhai Patel'),
    (N'classic', N'Jawaharlal Nehru'),
    (N'classic', N'B. R. Ambedkar'),
    (N'modern',  N'Jawaharlal Nehru'),
    (N'modern',  N'B. R. Ambedkar'),
    (N'modern',  N'Lal Bahadur Shastri'),
    (N'modern',  N'Atal Bihari Vajpayee'),
    (N'modern',  N'A. P. J. Abdul Kalam'),
    (N'modern',  N'Ratan Tata')
) AS v([SetName], [Author])
WHERE NOT EXISTS (
    SELECT 1 FROM [practice].[AuthorSets] AS s
    WHERE s.[SetName] = v.[SetName] AND s.[Author] = v.[Author]
);

SELECT
    (SELECT COUNT(*) FROM [practice].[Tags])            AS Tags,
    (SELECT COUNT(*) FROM [practice].[QuoteTags])       AS QuoteTags,
    (SELECT COUNT(*) FROM [practice].[QuoteCategories]) AS QuoteCategories,
    (SELECT COUNT(*) FROM [practice].[AuthorSets])      AS AuthorSets;
