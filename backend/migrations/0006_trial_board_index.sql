-- The per-track leaderboard reads every account's document for one key (src/lib/racing/trialRecords.js).
-- The primary key starts with slot_id, so without this index each request reads the whole table.
-- Built inside the migration transaction: the table is small, and a brief write lock is acceptable.
CREATE INDEX IF NOT EXISTS game_slot_doc_key_idx ON game_slot_doc (doc_key);
