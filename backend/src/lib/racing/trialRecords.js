/**
 * Drift Circuit rules for the generic save store (`../gameSaves.js`).
 *
 * The game keeps one slot per account, named `drift_circuit`, holding one document per circuit
 * layout revision. The slot name, key pattern and record field names are a contract with the
 * game client (`RacingApiClient`, `TrialRecord`) and with rows already stored.
 */
import { HttpError } from '../errors.js';
import { MIN_TOTAL_SECONDS } from './trialFloors.js';

/** Stable `game_slot.character` value of the Drift Circuit slot. */
export const RACING_SLOT = 'drift_circuit';

/** Versioned document keys for personal bests, e.g. `trial_stratos_docks_r2`. */
export const TRIAL_DOC_KEY = /^trial_[a-z0-9]+(?:_[a-z0-9]+)*_r[1-9][0-9]{0,9}$/;

/**
 * Check that a version-one record describes the circuit revision named by its storage key.
 * @param {{key: string, schemaVersion?: number, value: any}} doc
 * @throws {HttpError} 400 when the record and key disagree or a time is not plausible
 */
export function validateTrialRecord({ key, schemaVersion = 1, value }) {
  if (schemaVersion !== 1 || value.Version !== 1
      || typeof value.Circuit !== 'string' || !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(value.Circuit)
      || !Number.isInteger(value.Revision) || value.Revision < 1 || value.Revision > 2_147_483_647
      || key !== `trial_${value.Circuit.replaceAll('-', '_')}_r${value.Revision}`
      || !Number.isFinite(value.BestLap) || value.BestLap <= 0
      || !Number.isFinite(value.BestTotal) || value.BestTotal <= value.BestLap
      || value.BestTotal < (MIN_TOTAL_SECONDS[key] ?? 0)) {
    throw new HttpError(400, { detail: 'A trial document must contain version-one best times for its circuit revision.' });
  }
}

/**
 * Keep each best independently. The fastest total owns every field describing that run.
 * @param {any} current stored record, or undefined
 * @param {any} incoming validated record from the game
 * @returns {any} the record to store
 */
export function mergeTrialRecord(current, incoming) {
  if (!current) return incoming;
  const fastestRun = incoming.BestTotal < current.BestTotal ? incoming : current;
  return { ...fastestRun, BestLap: Math.min(current.BestLap, incoming.BestLap) };
}

/**
 * The public board of one circuit layout: each active account's fastest three-lap total, fastest
 * first. Times are reported by the game and are not verified; totals too quick to have been driven
 * are left out, including any stored before they were refused. Only usernames and times are returned.
 * @param {import('pg').Pool} pool
 * @param {unknown} key a trial document key from the query string
 * @param {number} [limit]
 * @throws {HttpError} 400 when `key` is not one trial document key
 */
export async function trialLeaderboard(pool, key, limit = 50) {
  if (typeof key !== 'string' || !TRIAL_DOC_KEY.test(key)) {
    throw new HttpError(400, { detail: 'Name one circuit layout, such as trial_stratos_docks_r2.' });
  }
  const rows = await pool.query(
    `SELECT u.username, min((d.value->>'BestTotal')::double precision) AS best
       FROM game_slot_doc d
       JOIN game_slot s ON s.id = d.slot_id
       JOIN accounts_user u ON u.id = s.user_id
      WHERE d.doc_key = $1 AND s.character = $2 AND u.is_active
        AND (d.value->>'BestTotal')::double precision >= $4
      GROUP BY u.id, u.username
      ORDER BY best, u.username
      LIMIT $3`, [key, RACING_SLOT, limit, MIN_TOTAL_SECONDS[key] ?? 0]);
  return rows.rows.map((r, i) => ({ rank: i + 1, username: r.username, time: r.best }));
}

/**
 * Find the account's Drift Circuit slot row, creating it on first use. Must run inside a
 * transaction: it locks the account row so two first uploads cannot create two slots.
 * @param {import('pg').PoolClient} client
 * @param {number} userId
 * @returns {Promise<object>} the `game_slot` row; the oldest one if an earlier client made several
 */
export async function findOrCreateRacingSlot(client, userId) {
  await client.query('SELECT id FROM accounts_user WHERE id = $1 FOR NO KEY UPDATE', [userId]);
  const existing = await client.query(
    'SELECT * FROM game_slot WHERE user_id = $1 AND character = $2 ORDER BY id LIMIT 1',
    [userId, RACING_SLOT]);
  if (existing.rows[0]) return existing.rows[0];
  const inserted = await client.query(
    'INSERT INTO game_slot (user_id, character) VALUES ($1, $2) RETURNING *', [userId, RACING_SLOT]);
  return inserted.rows[0];
}

/**
 * Refuse commits that would rename the racing slot or put trial documents anywhere else.
 * @param {{character: string}} row the locked `game_slot` row
 * @param {{slot: {character?: string}, docs: {key: string}[]}} commit validated commit
 * @throws {HttpError} 400
 */
export function assertRacingSlotRules(row, commit) {
  const racing = row.character === RACING_SLOT;
  const character = commit.slot.character?.trim();
  if (character && character !== row.character && (racing || character === RACING_SLOT)) {
    throw new HttpError(400, { detail: 'The Drift Circuit slot identity cannot change.' });
  }
  if (!racing && commit.docs.some((doc) => TRIAL_DOC_KEY.test(doc.key))) {
    throw new HttpError(400, { detail: 'Trial documents belong in the Drift Circuit slot.' });
  }
}
