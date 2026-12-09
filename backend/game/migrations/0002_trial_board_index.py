"""Index for the per-circuit leaderboard (`game/racing/trials.py`).

The `game_slot_doc` primary key starts with `slot_id`, so without this index each leaderboard
request reads the whole table. `IF NOT EXISTS` / `IF EXISTS` let databases that already have the
index (made by the Express migration 0006) adopt this migration unchanged.
"""
from django.db import migrations


class Migration(migrations.Migration):
    dependencies = [('game', '0001_initial')]

    operations = [
        migrations.RunSQL(
            'CREATE INDEX IF NOT EXISTS game_slot_doc_key_idx ON game_slot_doc (doc_key);',
            reverse_sql='DROP INDEX IF EXISTS game_slot_doc_key_idx;'),
    ]
