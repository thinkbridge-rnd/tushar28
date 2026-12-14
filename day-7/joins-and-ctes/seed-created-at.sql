-- Day 7 setup: give each seeded quote its own CreatedAt.
-- All 20 quotes were inserted in one statement, so they share one timestamp
-- and "most recent quote" would be a tie. Dates are spread out so that,
-- for several authors, the latest quote is NOT the one with the highest Id.
-- Matches on Text, so it is safe to re-run.

UPDATE q
SET q.[CreatedAt] = v.[CreatedAt]
FROM [Quotes] AS q
INNER JOIN (VALUES
    (N'Dream, dream, dream. Dreams transform into thoughts and thoughts result in action.',               CAST('2026-09-03T09:15:00' AS datetime2)),
    (N'If you want to shine like a sun, first burn like a sun.',                                          CAST('2026-11-28T18:40:00' AS datetime2)),
    (N'You have to dream before your dreams can come true.',                                              CAST('2026-10-12T07:05:00' AS datetime2)),
    (N'Excellence is a continuous process and not an accident.',                                          CAST('2026-11-02T21:30:00' AS datetime2)),
    (N'All of us do not have equal talent. But, all of us have an equal opportunity to develop our talents.', CAST('2026-09-21T13:00:00' AS datetime2)),
    (N'You can change friends but not neighbours.',                                                       CAST('2026-10-25T11:20:00' AS datetime2)),
    (N'Victory and defeat are a part of life, which are to be seen with equanimity.',                     CAST('2026-09-14T16:45:00' AS datetime2)),
    (N'Be the change that you wish to see in the world.',                                                 CAST('2026-09-08T10:00:00' AS datetime2)),
    (N'The weak can never forgive. Forgiveness is the attribute of the strong.',                          CAST('2026-11-19T08:10:00' AS datetime2)),
    (N'Arise, awake, and stop not till the goal is reached.',                                             CAST('2026-11-30T19:55:00' AS datetime2)),
    (N'Take up one idea. Make that one idea your life.',                                                  CAST('2026-10-03T06:30:00' AS datetime2)),
    (N'You can''t cross the sea merely by standing and staring at the water.',                            CAST('2026-09-27T12:00:00' AS datetime2)),
    (N'Faith is the bird that feels the light when the dawn is still dark.',                              CAST('2026-11-11T22:15:00' AS datetime2)),
    (N'A moment comes, which comes but rarely in history, when we step out from the old to the new.',     CAST('2026-08-15T00:00:00' AS datetime2)),
    (N'They may kill me, but they cannot kill my ideas.',                                                 CAST('2026-09-28T05:30:00' AS datetime2)),
    (N'Give me blood, and I shall give you freedom.',                                                     CAST('2026-10-21T17:00:00' AS datetime2)),
    (N'Cultivation of mind should be the ultimate aim of human existence.',                               CAST('2026-11-26T10:00:00' AS datetime2)),
    (N'Every citizen of India must remember that he is an Indian and he has every right in this country but with certain duties.', CAST('2026-10-31T09:00:00' AS datetime2)),
    (N'I don''t believe in taking right decisions. I take decisions and then make them right.',          CAST('2026-12-01T14:20:00' AS datetime2)),
    (N'Jai Jawan, Jai Kisan.',                                                                            CAST('2026-10-02T08:00:00' AS datetime2))
) AS v([Text], [CreatedAt])
    ON CAST(q.[Text] AS nvarchar(4000)) = v.[Text];

SELECT @@ROWCOUNT AS RowsUpdated;
