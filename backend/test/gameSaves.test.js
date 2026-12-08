/**
 * Per-account game saves (2026-11-18): ownership, all-or-nothing commits, retry-safe receipts,
 * revision conflicts, schema guards, limits, account documents, the public leaderboard and
 * account deletion removing every save row.
 */
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { describe, it } from 'node:test';
import request from 'supertest';

import { deleteAccount } from '../src/lib/accountDeletion.js';
import { MAX_DOC_BYTES } from '../src/lib/gameSaves.js';
import { MIN_TOTAL_SECONDS } from '../src/lib/racing/trialFloors.js';
import { issueTokenPair } from '../src/lib/tokens.js';
import { baseConfig, makeApp, makeUser, pool, useDatabase } from './helpers.js';

useDatabase();

/** Authorization header for an account's access token. */
const bearer = (token) => ({ Authorization: `Bearer ${token}` });

/** A user with an access token and a fresh app. */
async function player(name, overrides) {
  const ctx = makeApp(overrides);
  const user = await makeUser({ username: name, email: `${name}@example.com`, country: 'Japan' });
  const pair = await issueTokenPair(pool, baseConfig, user.id);
  return { ...ctx, user, auth: bearer(pair.access) };
}

/** Create a slot and return its id. */
async function newSlot(app, auth, character = 'Cyber Shogun') {
  const res = await request(app).post('/api/game/slots/').set(auth).send({ character });
  assert.equal(res.status, 201);
  return res.body.id;
}

/** Minimal world document for existing save tests. */
const world = (x) => ({ Version: 1, World: 'la', Position: { X: x, Y: 0 } });

/** Builds a racing commit whose total-run metadata identifies which run won. */
function trialCommit(expectRevision, bestLap = 30, bestTotal = 100, revision = 2) {
  const key = `trial_cyber_grave_circuit_r${revision}`;
  return {
    expectRevision, token: randomUUID(), receipt: { kind: 'trial_record', value: { key } },
    docs: [{ key, schemaVersion: 1, value: {
      Version: 1, Circuit: 'cyber-grave-circuit', Revision: revision,
      BestLap: bestLap, BestTotal: bestTotal, DriverId: `driver-${bestTotal}`,
      DriverName: `Driver ${bestTotal}`, Checkpoints: [bestTotal / 2, bestTotal], Poses: [{ Time: bestTotal }],
    } }],
  };
}

describe('Drift Circuit saves', () => {
  it('reuses the dedicated slot for concurrent creates by one account only', async () => {
    const a = await player('alpha');
    const b = await player('bravo');
    const regular = await newSlot(a.app, a.auth);
    const [first, second] = await Promise.all([
      newSlot(a.app, a.auth, 'drift_circuit'), newSlot(a.app, a.auth, 'drift_circuit'),
    ]);
    assert.equal(first, second);
    assert.notEqual(first, regular);
    assert.notEqual(first, await newSlot(b.app, b.auth, 'drift_circuit'));
    const slots = (await request(a.app).get('/api/game/slots/').set(a.auth)).body;
    assert.deepEqual(slots.filter((slot) => slot.character === 'drift_circuit').map((slot) => slot.id), [first]);
  });

  it('requires ownership and accepts only matching versioned racing documents in the dedicated slot', async () => {
    const a = await player('alpha');
    const b = await player('bravo');
    const racing = await newSlot(a.app, a.auth, 'drift_circuit');
    const regular = await newSlot(a.app, a.auth);
    const path = `/api/game/slots/${racing}/commit/`;
    const commit = trialCommit(0);
    assert.equal((await request(a.app).post(path).send(commit)).status, 401);
    assert.equal((await request(b.app).post(path).set(b.auth).send(commit)).status, 404);
    assert.equal((await request(a.app).post(`/api/game/slots/${regular}/commit/`).set(a.auth).send(commit)).status, 400);
    assert.equal((await request(a.app).post(path).set(a.auth).send({ ...commit, slot: { character: 'other' } })).status, 400);
    for (const key of ['trial_cyber_grave_circuit', 'trial_cyber_grave_circuit_r1']) {
      assert.equal((await request(a.app).post(path).set(a.auth).send({
        ...commit, docs: [{ ...commit.docs[0], key }],
      })).status, 400);
    }
    const saved = await request(a.app).post(path).set(a.auth).send(commit);
    assert.equal(saved.status, 200);
    assert.equal(saved.body.slot.character, 'drift_circuit');
    assert.equal(saved.body.slot.total_score, 0);
    assert.deepEqual(saved.body.docs[commit.docs[0].key].value, commit.docs[0].value);
  });

  it('merges independent bests after a conflict and keeps total-run data through slower writes', async () => {
    const { app, auth } = await player('alpha');
    const id = await newSlot(app, auth, 'drift_circuit');
    const path = `/api/game/slots/${id}/commit/`;
    const first = trialCommit(0);
    const lap = trialCommit(0, 25, 110);
    assert.equal((await request(app).post(path).set(auth).send(first)).body.slot.revision, 1);
    const conflict = await request(app).post(path).set(auth).send(lap);
    assert.equal(conflict.status, 409);
    assert.equal(conflict.body.error, 'revision_conflict');
    lap.expectRevision = conflict.body.slot.revision;
    const merged = await request(app).post(path).set(auth).send(lap);
    const key = first.docs[0].key;
    assert.deepEqual(merged.body.docs[key].value, { ...first.docs[0].value, BestLap: 25 });
    assert.equal((await request(app).post(path).set(auth).send(lap)).body.status, 'alreadyCommitted');

    const total = trialCommit(merged.body.slot.revision, 27, 90);
    delete total.docs[0].value.Poses;
    const faster = await request(app).post(path).set(auth).send(total);
    const slower = await request(app).post(path).set(auth).send(trialCommit(faster.body.slot.revision, 31, 115));
    assert.deepEqual(slower.body.docs[key].value, { ...total.docs[0].value, BestLap: 25 });
    const earlierCourse = trialCommit(slower.body.slot.revision, 20, 80, 1);
    const isolated = await request(app).post(path).set(auth).send(earlierCourse);
    assert.equal(isolated.status, 200);
    assert.deepEqual(isolated.body.docs[key].value, slower.body.docs[key].value);
    assert.deepEqual(isolated.body.docs[earlierCourse.docs[0].key].value, earlierCourse.docs[0].value);
  });
});

describe('Game save slots', () => {
  it('creates, lists, reads and deletes only the signed-in player\'s slots', async () => {
    const a = await player('alpha');
    const b = await player('bravo');
    const id = await newSlot(a.app, a.auth);
    assert.deepEqual((await request(a.app).get('/api/game/slots/').set(a.auth)).body.map((s) => s.id), [id]);
    assert.deepEqual((await request(b.app).get('/api/game/slots/').set(b.auth)).body, []);
    assert.equal((await request(b.app).get(`/api/game/slots/${id}/`).set(b.auth)).status, 404, 'another player sees nothing');
    assert.equal((await request(b.app).delete(`/api/game/slots/${id}/`).set(b.auth)).status, 404);
    assert.equal((await request(b.app).post(`/api/game/slots/${id}/commit/`).set(b.auth).send({ expectRevision: 0 })).status, 404);
    const got = await request(a.app).get(`/api/game/slots/${id}/`).set(a.auth);
    assert.equal(got.body.slot.character, 'Cyber Shogun');
    assert.equal(got.body.slot.current_level, 1);
    assert.equal(got.body.slot.revision, 0);
    assert.deepEqual(got.body.docs, {});
    assert.equal((await request(a.app).delete(`/api/game/slots/${id}/`).set(a.auth)).status, 200);
    assert.deepEqual((await request(a.app).get('/api/game/slots/').set(a.auth)).body, []);
  });

  it('refuses signed-out requests', async () => {
    const { app } = makeApp();
    assert.equal((await request(app).get('/api/game/slots/')).status, 401);
    assert.equal((await request(app).post('/api/game/slots/').send({ character: 'x' })).status, 401);
    assert.equal((await request(app).get('/api/game/account-docs/')).status, 401);
  });

  it('deletes all of a player\'s slots and nobody else\'s', async () => {
    const a = await player('alpha');
    const b = await player('bravo');
    await newSlot(a.app, a.auth); await newSlot(a.app, a.auth);
    const kept = await newSlot(b.app, b.auth);
    assert.equal((await request(a.app).delete('/api/game/slots/').set(a.auth)).body.deleted, 2);
    assert.deepEqual((await request(b.app).get('/api/game/slots/').set(b.auth)).body.map((s) => s.id), [kept]);
  });
});

describe('Commits', () => {
  it('applies documents, slot changes and a receipt together and bumps the revision', async () => {
    const { app, auth } = await player('alpha');
    const id = await newSlot(app, auth);
    const token = randomUUID();
    const res = await request(app).post(`/api/game/slots/${id}/commit/`).set(auth).send({
      expectRevision: 0, token, receipt: { kind: 'mission_completion', value: { mission: 3, score: 40 } },
      slot: { levelAtLeast: 4, scoreAdd: 40, character: 'Oceanus' },
      docs: [{ key: 'world', schemaVersion: 1, value: world(10) }, { key: 'world:kyoto', value: world(5) }],
    });
    assert.equal(res.status, 200);
    assert.equal(res.body.status, 'committed');
    assert.equal(res.body.slot.revision, 1);
    assert.equal(res.body.slot.current_level, 4);
    assert.equal(res.body.slot.total_score, 40);
    assert.equal(res.body.slot.character, 'Oceanus');
    assert.deepEqual(Object.keys(res.body.docs).sort(), ['world', 'world:kyoto']);
  });

  it('a retry with the same token awards nothing again, even after the revision moved on', async () => {
    const { app, auth } = await player('alpha');
    const id = await newSlot(app, auth);
    const body = { expectRevision: 0, token: randomUUID(), receipt: { kind: 'quest', value: { quest: 'q1' } }, slot: { scoreAdd: 25 } };
    assert.equal((await request(app).post(`/api/game/slots/${id}/commit/`).set(auth).send(body)).body.status, 'committed');
    const retry = await request(app).post(`/api/game/slots/${id}/commit/`).set(auth).send(body);
    assert.equal(retry.status, 200);
    assert.equal(retry.body.status, 'alreadyCommitted');
    assert.equal(retry.body.slot.total_score, 25);
    const reused = await request(app).post(`/api/game/slots/${id}/commit/`).set(auth)
      .send({ ...body, expectRevision: 1, receipt: { kind: 'quest', value: { quest: 'other' } } });
    assert.equal(reused.status, 409);
    assert.equal(reused.body.error, 'receipt_mismatch');
  });

  it('eight concurrent retries of one result award exactly once', async () => {
    const { app, auth } = await player('alpha');
    const id = await newSlot(app, auth);
    const body = { expectRevision: 0, token: randomUUID(), receipt: { kind: 'mission_completion', value: { mission: 6, score: 37 } },
      slot: { levelAtLeast: 7, scoreAdd: 37 } };
    const results = await Promise.all(Array.from({ length: 8 }, () => request(app).post(`/api/game/slots/${id}/commit/`).set(auth).send(body)));
    assert.ok(results.every((r) => r.status === 200));
    assert.equal(results.filter((r) => r.body.status === 'committed').length, 1);
    const slot = (await request(app).get(`/api/game/slots/${id}/`).set(auth)).body.slot;
    assert.equal(slot.total_score, 37);
    assert.equal(slot.current_level, 7);
  });

  it('two different commits from the same revision: one wins, the other gets the current save back', async () => {
    const { app, auth } = await player('alpha');
    const id = await newSlot(app, auth);
    const first = request(app).post(`/api/game/slots/${id}/commit/`).set(auth).send({ expectRevision: 0, docs: [{ key: 'world', value: world(1) }] });
    const second = request(app).post(`/api/game/slots/${id}/commit/`).set(auth).send({ expectRevision: 0, docs: [{ key: 'world', value: world(2) }] });
    const [r1, r2] = await Promise.all([first, second]);
    assert.deepEqual([r1.status, r2.status].sort(), [200, 409]);
    const loser = r1.status === 409 ? r1 : r2;
    assert.equal(loser.body.error, 'revision_conflict');
    assert.equal(loser.body.slot.revision, 1, 'the conflict answer carries the current save');
    assert.ok(loser.body.docs.world);
  });

  it('never lowers the level and never overwrites a newer document version', async () => {
    const { app, auth } = await player('alpha');
    const id = await newSlot(app, auth);
    await request(app).post(`/api/game/slots/${id}/commit/`).set(auth).send({ expectRevision: 0, slot: { levelAtLeast: 9 }, docs: [{ key: 'progression', schemaVersion: 2, value: { a: 1 } }] });
    const lower = await request(app).post(`/api/game/slots/${id}/commit/`).set(auth).send({ expectRevision: 1, slot: { levelAtLeast: 3 } });
    assert.equal(lower.body.slot.current_level, 9);
    const older = await request(app).post(`/api/game/slots/${id}/commit/`).set(auth).send({ expectRevision: 2, docs: [{ key: 'progression', schemaVersion: 1, value: { a: 0 } }] });
    assert.equal(older.status, 409);
    assert.equal(older.body.error, 'schema_newer');
    const after = (await request(app).get(`/api/game/slots/${id}/`).set(auth)).body;
    assert.deepEqual(after.docs.progression, { schemaVersion: 2, value: { a: 1 } });
    assert.equal(after.slot.revision, 2, 'a refused commit changes nothing');
  });

  it('rejects bad keys, bad shapes and oversized documents', async () => {
    const { app, auth } = await player('alpha');
    const id = await newSlot(app, auth);
    const send = (body) => request(app).post(`/api/game/slots/${id}/commit/`).set(auth).send(body);
    assert.equal((await send({ docs: [] })).status, 400, 'expectRevision is required');
    assert.equal((await send({ expectRevision: 0, docs: [{ key: 'user_settings', value: {} }] })).status, 400, 'account keys are not slot keys');
    assert.equal((await send({ expectRevision: 0, docs: [{ key: 'world:../x', value: {} }] })).status, 400);
    assert.equal((await send({ expectRevision: 0, docs: [{ key: 'world', value: 'text' }] })).status, 400);
    assert.equal((await send({ expectRevision: 0, token: 'not-a-uuid', receipt: { kind: 'quest', value: 1 } })).status, 400);
    assert.equal((await send({ expectRevision: 0, token: randomUUID() })).status, 400, 'a token needs a receipt');
    assert.equal((await send({ expectRevision: 0, slot: { scoreAdd: -5 } })).status, 400);
    const big = { blob: 'x'.repeat(MAX_DOC_BYTES) };
    assert.equal((await send({ expectRevision: 0, docs: [{ key: 'world', value: big }] })).status, 413);
  });

  it('limits save writes per player', async () => {
    const { app, auth } = await player('alpha', { gameWritesPerUserPerMinute: 3 });
    const id = await newSlot(app, auth);
    const statuses = [];
    for (let i = 1; i <= 3; i += 1) {
      statuses.push((await request(app).post(`/api/game/slots/${id}/commit/`).set(auth).send({ expectRevision: i - 1 })).status);
    }
    assert.deepEqual(statuses, [200, 200, 429], 'creating the slot counted as the first write');
  });
});

describe('Account documents and leaderboard', () => {
  it('stores whitelisted settings per account', async () => {
    const a = await player('alpha');
    const b = await player('bravo');
    assert.equal((await request(a.app).put('/api/game/account-docs/user_settings/').set(a.auth).send({ display_mode: 2 })).status, 200);
    assert.equal((await request(a.app).put('/api/game/account-docs/operative_progression/').set(a.auth).send({ GlobalSparksBank: 300 })).status, 200);
    assert.equal((await request(a.app).put('/api/game/account-docs/anything/').set(a.auth).send({ x: 1 })).status, 404);
    assert.equal((await request(a.app).put('/api/game/account-docs/user_settings/').set(a.auth).send([1])).status, 400);
    const docs = (await request(a.app).get('/api/game/account-docs/').set(a.auth)).body;
    assert.deepEqual(docs.user_settings, { display_mode: 2 });
    assert.deepEqual((await request(b.app).get('/api/game/account-docs/').set(b.auth)).body, {});
  });

  it('ranks accounts by their best slot and shows only usernames', async () => {
    const a = await player('alpha');
    const b = await player('bravo');
    for (const [p, scores] of [[a, [50, 120]], [b, [90]]]) {
      for (const score of scores) {
        const id = await newSlot(p.app, p.auth);
        await request(p.app).post(`/api/game/slots/${id}/commit/`).set(p.auth).send({ expectRevision: 0, slot: { scoreAdd: score } });
      }
    }
    const board = (await request(makeApp().app).get('/api/game/leaderboard/')).body;
    assert.deepEqual(board.map((r) => [r.rank, r.username, r.score]), [[1, 'alpha', 120], [2, 'bravo', 90]]);
    assert.deepEqual(Object.keys(board[0]).sort(), ['level', 'rank', 'score', 'username']);
  });

  it('ranks each track by the fastest three-lap total', async () => {
    const record = (circuit, BestTotal) => ({ Version: 1, Circuit: circuit, Revision: 2, BestLap: 30, BestTotal });
    const upload = async (p, id, circuit, total, expectRevision) => {
      const key = `trial_${circuit.replaceAll('-', '_')}_r2`;
      const res = await request(p.app).post(`/api/game/slots/${id}/commit/`).set(p.auth)
        .send({ expectRevision, docs: [{ key, value: record(circuit, total) }] });
      assert.equal(res.status, 200);
    };
    for (const [name, totals] of [['alpha', [101.5, 99]], ['bravo', [100.25]]]) {
      const p = await player(name);
      const slot = await request(p.app).post('/api/game/slots/').set(p.auth).send({ character: 'drift_circuit' });
      for (const [i, total] of totals.entries()) await upload(p, slot.body.id, 'stratos-docks', total, i);
      if (name === 'alpha') await upload(p, slot.body.id, 'little-tokyo-skyport', 200, totals.length);
    }
    const get = (query) => request(makeApp().app).get(`/api/game/leaderboard/${query}`);
    assert.deepEqual((await get('?trial=trial_stratos_docks_r2')).body,
      [{ rank: 1, username: 'alpha', time: 99 }, { rank: 2, username: 'bravo', time: 100.25 }]);
    assert.deepEqual((await get('?trial=trial_little_tokyo_skyport_r2')).body, [{ rank: 1, username: 'alpha', time: 200 }]);
    assert.deepEqual((await get('?trial=trial_stratos_docks_r1')).body, [], 'an old layout has its own board');
    for (const query of ['?trial=world', '?trial=trial_x_r1&trial=trial_y_r1']) {
      assert.equal((await get(query)).status, 400, query);
    }
  });

  it('refuses and hides totals too quick to have been driven', async () => {
    const { app, auth, user } = await player('alpha');
    const slot = await request(app).post('/api/game/slots/').set(auth).send({ character: 'drift_circuit' });
    const key = 'trial_stratos_docks_r2';
    const value = (BestTotal) => ({ Version: 1, Circuit: 'stratos-docks', Revision: 2, BestLap: 1, BestTotal });
    const send = (total) => request(app).post(`/api/game/slots/${slot.body.id}/commit/`).set(auth)
      .send({ expectRevision: 0, docs: [{ key, value: value(total) }] });
    assert.equal((await send(MIN_TOTAL_SECONDS[key] - 0.5)).status, 400);

    // A time stored before the floor existed stays in the account but is not ranked.
    await pool.query('INSERT INTO game_slot_doc (slot_id, doc_key, value) VALUES ($1, $2, $3)',
      [slot.body.id, key, value(5)]);
    const board = () => request(makeApp().app).get(`/api/game/leaderboard/?trial=${key}`);
    assert.deepEqual((await board()).body, []);
    await pool.query('UPDATE game_slot_doc SET value = $1', [value(MIN_TOTAL_SECONDS[key])]);
    assert.deepEqual((await board()).body, [{ rank: 1, username: user.username, time: MIN_TOTAL_SECONDS[key] }]);
  });

  it('account deletion removes every save row for that account only', async () => {
    const a = await player('alpha');
    const b = await player('bravo');
    const id = await newSlot(a.app, a.auth);
    await request(a.app).post(`/api/game/slots/${id}/commit/`).set(a.auth).send({ expectRevision: 0, token: randomUUID(),
      receipt: { kind: 'quest', value: { q: 1 } }, docs: [{ key: 'world', value: world(1) }] });
    await request(a.app).put('/api/game/account-docs/user_settings/').set(a.auth).send({ display_mode: 1 });
    await newSlot(b.app, b.auth);
    await deleteAccount(pool, a.user.id);
    const count = async (table, where = 'true') => (await pool.query(`SELECT count(*)::int AS n FROM ${table} WHERE ${where}`)).rows[0].n;
    assert.equal(await count('game_slot', `user_id = ${a.user.id}`), 0);
    assert.equal(await count('game_slot_doc'), 0);
    assert.equal(await count('game_slot_receipt'), 0);
    assert.equal(await count('game_account_doc'), 0);
    assert.equal(await count('game_slot', `user_id = ${b.user.id}`), 1);
  });

  it('the migration drops the old unowned save tables', async () => {
    const old = await pool.query("SELECT to_regclass('public.game_state') AS a, to_regclass('public.game_sessions') AS b");
    assert.deepEqual(old.rows[0], { a: null, b: null });
  });
});
