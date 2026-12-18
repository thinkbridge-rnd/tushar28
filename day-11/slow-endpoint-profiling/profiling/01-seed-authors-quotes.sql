-- Day 11: seed Indian authors and 100,000 quotes into the Azure SQL database
-- [QuotesPerfDb]. Run it with 01-seed.ps1.
--
-- Run after the API's InitialCreate migration. Safe to re-run: it empties
-- both tables first.
--
-- Shape: 25 authors, 64 distinct, widely quoted lines. Each line is repeated
-- with a different CreatedAt over two years (~1,500 rows per line), giving
-- 100,000 quotes in all.

SET NOCOUNT ON;

DECLARE @TargetQuotes int = 100000;

BEGIN TRANSACTION;

DELETE FROM dbo.Quotes;
DELETE FROM dbo.Authors;
-- Restart Ids at 1. Only after a previous run: on a never-used table,
-- RESEED 0 would make the first Id 0 instead of 1.
IF (SELECT last_value FROM sys.identity_columns
    WHERE [object_id] = OBJECT_ID(N'dbo.Authors')) IS NOT NULL
    DBCC CHECKIDENT (N'dbo.Authors', RESEED, 0) WITH NO_INFOMSGS;
IF (SELECT last_value FROM sys.identity_columns
    WHERE [object_id] = OBJECT_ID(N'dbo.Quotes')) IS NOT NULL
    DBCC CHECKIDENT (N'dbo.Quotes', RESEED, 0) WITH NO_INFOMSGS;

INSERT INTO dbo.Authors (Name, KnownFor) VALUES
    (N'A. P. J. Abdul Kalam',       N'11th President of India, aerospace scientist ("Missile Man of India")'),
    (N'Atal Bihari Vajpayee',       N'10th Prime Minister of India, poet'),
    (N'Mahatma Gandhi',             N'Leader of the Indian independence movement'),
    (N'Swami Vivekananda',          N'Monk and philosopher'),
    (N'Rabindranath Tagore',        N'Poet, Nobel Prize in Literature 1913'),
    (N'Jawaharlal Nehru',           N'1st Prime Minister of India'),
    (N'Bhagat Singh',               N'Revolutionary freedom fighter'),
    (N'Subhas Chandra Bose',        N'Freedom fighter, leader of the Indian National Army'),
    (N'Sardar Vallabhbhai Patel',   N'1st Deputy Prime Minister of India ("Iron Man of India")'),
    (N'B. R. Ambedkar',             N'Chief architect of the Constitution of India'),
    (N'Lal Bahadur Shastri',        N'2nd Prime Minister of India'),
    (N'Bal Gangadhar Tilak',        N'Freedom fighter ("Lokmanya")'),
    (N'Rani Lakshmibai',            N'Queen of Jhansi, leader in the 1857 uprising'),
    (N'Sarojini Naidu',             N'Poet and freedom fighter ("Nightingale of India")'),
    (N'Indira Gandhi',              N'3rd Prime Minister of India'),
    (N'Ratan Tata',                 N'Industrialist, chairman of Tata Sons'),
    (N'Dhirubhai Ambani',           N'Founder of Reliance Industries'),
    (N'Sachin Tendulkar',           N'Cricketer'),
    (N'Kalpana Chawla',             N'Astronaut, first woman of Indian origin in space'),
    (N'C. V. Raman',                N'Physicist, Nobel Prize in Physics 1930'),
    (N'Srinivasa Ramanujan',        N'Mathematician'),
    (N'Vikram Sarabhai',            N'Physicist, father of the Indian space programme'),
    (N'Mother Teresa',              N'Missionary, Nobel Peace Prize 1979'),
    (N'Kabir',                      N'15th-century poet-saint'),
    (N'Chanakya',                   N'Ancient teacher, philosopher and royal adviser');

CREATE TABLE #BaseQuotes (
    Rn          int IDENTITY(1, 1) PRIMARY KEY,
    AuthorName  nvarchar(100)  NOT NULL,
    Text        nvarchar(1000) NOT NULL
);

INSERT INTO #BaseQuotes (AuthorName, Text) VALUES
    (N'A. P. J. Abdul Kalam', N'Dream, dream, dream. Dreams transform into thoughts and thoughts result in action.'),
    (N'A. P. J. Abdul Kalam', N'You have to dream before your dreams can come true.'),
    (N'A. P. J. Abdul Kalam', N'If you want to shine like a sun, first burn like a sun.'),
    (N'A. P. J. Abdul Kalam', N'Excellence is a continuous process and not an accident.'),
    (N'A. P. J. Abdul Kalam', N'All of us do not have equal talent. But, all of us have an equal opportunity to develop our talents.'),
    (N'A. P. J. Abdul Kalam', N'Don''t take rest after your first victory because if you fail in second, more lips are waiting to say that your first victory was just luck.'),

    (N'Atal Bihari Vajpayee', N'You can change friends but not neighbours.'),
    (N'Atal Bihari Vajpayee', N'छोटे मन से कोई बड़ा नहीं होता, टूटे मन से कोई खड़ा नहीं होता।'),
    (N'Atal Bihari Vajpayee', N'Victory and defeat are a part of life, which are to be viewed with equanimity.'),
    (N'Atal Bihari Vajpayee', N'I will not accept defeat, I will not pick a fight; on the brow of time I write and erase, I sing a new song.'),

    (N'Mahatma Gandhi', N'The weak can never forgive. Forgiveness is the attribute of the strong.'),
    (N'Mahatma Gandhi', N'Live as if you were to die tomorrow. Learn as if you were to live forever.'),
    (N'Mahatma Gandhi', N'The best way to find yourself is to lose yourself in the service of others.'),
    (N'Mahatma Gandhi', N'Strength does not come from physical capacity. It comes from an indomitable will.'),

    (N'Swami Vivekananda', N'Arise, awake, and stop not till the goal is reached.'),
    (N'Swami Vivekananda', N'Take up one idea. Make that one idea your life; think of it, dream of it, live on that idea.'),
    (N'Swami Vivekananda', N'You cannot believe in God until you believe in yourself.'),

    (N'Rabindranath Tagore', N'You can''t cross the sea merely by standing and staring at the water.'),
    (N'Rabindranath Tagore', N'Faith is the bird that feels the light when the dawn is still dark.'),
    (N'Rabindranath Tagore', N'Where the mind is without fear and the head is held high, into that heaven of freedom, my Father, let my country awake.'),
    (N'Rabindranath Tagore', N'Let your life lightly dance on the edges of Time like dew on the tip of a leaf.'),

    (N'Jawaharlal Nehru', N'At the stroke of the midnight hour, when the world sleeps, India will awake to life and freedom.'),
    (N'Jawaharlal Nehru', N'Failure comes only when we forget our ideals and objectives and principles.'),
    (N'Jawaharlal Nehru', N'Time is not measured by the passing of years but by what one does, what one feels, and what one achieves.'),

    (N'Bhagat Singh', N'They may kill me, but they cannot kill my ideas. They can crush my body, but they will not be able to crush my spirit.'),
    (N'Bhagat Singh', N'Lovers, lunatics and poets are made of the same stuff.'),
    (N'Bhagat Singh', N'Inquilab Zindabad!'),

    (N'Subhas Chandra Bose', N'Give me blood, and I will give you freedom!'),
    (N'Subhas Chandra Bose', N'One individual may die for an idea, but that idea will, after his death, incarnate itself in a thousand lives.'),

    (N'Sardar Vallabhbhai Patel', N'Every citizen of India must remember that he is an Indian and he has every right in this country but with certain duties.'),
    (N'Sardar Vallabhbhai Patel', N'Manpower without unity is not a strength unless it is harmonised and united properly, then it becomes a spiritual power.'),

    (N'B. R. Ambedkar', N'Educate, agitate, organise.'),
    (N'B. R. Ambedkar', N'I measure the progress of a community by the degree of progress which women have achieved.'),
    (N'B. R. Ambedkar', N'Life should be great rather than long.'),

    (N'Lal Bahadur Shastri', N'Jai Jawan, Jai Kisan.'),
    (N'Lal Bahadur Shastri', N'We believe in peace and peaceful development, not only for ourselves but for people all over the world.'),

    (N'Bal Gangadhar Tilak', N'Swaraj is my birthright, and I shall have it!'),
    (N'Bal Gangadhar Tilak', N'If God is to be tolerant of untouchability, I would not recognise Him as God at all.'),

    (N'Rani Lakshmibai', N'मैं अपनी झाँसी नहीं दूँगी।'),
    (N'Rani Lakshmibai', N'I shall not surrender my Jhansi.'),

    (N'Sarojini Naidu', N'A country''s greatness lies in its undying ideals of love and sacrifice that inspire the mothers of the race.'),
    (N'Sarojini Naidu', N'When there is oppression, the only self-respecting thing is to rise and say this shall cease today.'),

    (N'Indira Gandhi', N'You cannot shake hands with a clenched fist.'),
    (N'Indira Gandhi', N'Have a bias toward action. Let''s see something happen now.'),

    (N'Ratan Tata', N'I don''t believe in taking right decisions. I take decisions and then make them right.'),
    (N'Ratan Tata', N'Ups and downs in life are very important to keep us going, because a straight line even in an ECG means we are not alive.'),
    (N'Ratan Tata', N'None can destroy iron, but its own rust can. Likewise, none can destroy a person, but his own mindset can.'),

    (N'Dhirubhai Ambani', N'If you don''t build your dream, someone else will hire you to help build theirs.'),
    (N'Dhirubhai Ambani', N'Think big, think fast, think ahead. Ideas are no one''s monopoly.'),

    (N'Sachin Tendulkar', N'People throw stones at you and you convert them into milestones.'),
    (N'Sachin Tendulkar', N'Enjoy the game and chase your dreams. Dreams do come true.'),

    (N'Kalpana Chawla', N'The path from dreams to success does exist. May you have the vision to find it, the courage to get on to it, and the perseverance to follow it.'),
    (N'Kalpana Chawla', N'When you look at the stars and the galaxy, you feel that you are not just from any particular piece of land, but from the solar system.'),

    (N'C. V. Raman', N'Ask the right questions, and nature will open the doors to her secrets.'),

    (N'Srinivasa Ramanujan', N'An equation for me has no meaning unless it expresses a thought of God.'),

    (N'Vikram Sarabhai', N'We must be second to none in the application of advanced technologies to the real problems of man and society.'),

    (N'Mother Teresa', N'If you can''t feed a hundred people, then feed just one.'),
    (N'Mother Teresa', N'Not all of us can do great things. But we can do small things with great love.'),
    (N'Mother Teresa', N'Peace begins with a smile.'),

    (N'Kabir', N'I went looking for the wicked and found none; when I searched my own heart, there was none more wicked than me.'),
    (N'Kabir', N'What you would do tomorrow, do today; what you would do today, do now.'),

    (N'Chanakya', N'A person should not be too honest. Straight trees are cut first and honest people are victimised first.'),
    (N'Chanakya', N'Education is the best friend. An educated person is respected everywhere.'),
    (N'Chanakya', N'Before you start some work, always ask yourself three questions: Why am I doing it, what the results might be, and will I be successful.');

DECLARE @BaseCount int = (SELECT COUNT(*) FROM #BaseQuotes);

-- Row i reuses base quote ((i - 1) % @BaseCount) + 1, so every quote gets the
-- same number of copies and an author's share follows how many quotes they have.
-- CreatedAt is spread over the two years before 2026-12-01 (1,051,200 minutes).
WITH Numbers AS (
    SELECT TOP (@TargetQuotes)
        ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i
    FROM sys.all_objects AS a
    CROSS JOIN sys.all_objects AS b
)
INSERT INTO dbo.Quotes (AuthorId, Text, CreatedAt)
SELECT
    au.Id,
    q.Text,
    DATEADD(MINUTE, -CAST((n.i * 7919) % 1051200 AS int), CAST('2026-12-01T00:00:00' AS datetime2))
FROM Numbers AS n
JOIN #BaseQuotes AS q ON q.Rn = ((n.i - 1) % @BaseCount) + 1
JOIN dbo.Authors AS au ON au.Name = q.AuthorName;

DROP TABLE #BaseQuotes;

COMMIT TRANSACTION;

-- Fresh statistics, so the plans reflect the real 100k rows.
UPDATE STATISTICS dbo.Quotes WITH FULLSCAN;
UPDATE STATISTICS dbo.Authors WITH FULLSCAN;

SELECT
    (SELECT COUNT(*) FROM dbo.Authors) AS Authors,
    (SELECT COUNT(*) FROM dbo.Quotes)  AS Quotes;

SELECT TOP (5) a.Name, COUNT(*) AS Quotes
FROM dbo.Quotes AS q
JOIN dbo.Authors AS a ON a.Id = q.AuthorId
GROUP BY a.Name
ORDER BY Quotes DESC;
