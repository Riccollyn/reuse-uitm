import assert from 'node:assert/strict'
import { readFile } from 'node:fs/promises'

const readJson = async (path) => JSON.parse(await readFile(new URL(path, import.meta.url), 'utf8'))
const fixture = await readJson('./fixtures/ts10-reference.json')
const { Gemini: settings } = await readJson('../backend/ReUseUiTM.Api/appsettings.json')
const apiKey = process.env.Gemini__ApiKey
assert.ok(apiKey, 'Configure Gemini__ApiKey before running the live evaluation.')

const model = 'models/' + (process.env.Gemini__Model || settings.Model)
const dimensions = 768
const queries = [...fixture.calibration, ...fixture.holdout]
assert.equal(queries.length, 30)
assert.equal(new Set(queries.map(({ query }) => query.trim().toLowerCase())).size, 30)
const listingIds = new Set(fixture.listings.map(({ id }) => id))
for (const { relevantIds } of queries) {
  assert.ok(relevantIds.length > 0 && relevantIds.every((id) => listingIds.has(id)))
}

async function embed(texts) {
  const response = await fetch(`https://generativelanguage.googleapis.com/v1beta/${model}:batchEmbedContents`, {
    method: 'POST',
    headers: { 'content-type': 'application/json', 'x-goog-api-key': apiKey },
    body: JSON.stringify({
      requests: texts.map((text) => ({ model, content: { parts: [{ text }] }, outputDimensionality: dimensions })),
    }),
    signal: AbortSignal.timeout(30000),
  })
  assert.ok(response.ok, `Gemini returned HTTP ${response.status}`)
  const { embeddings } = await response.json()
  assert.equal(embeddings.length, texts.length)
  return embeddings.map(({ values }) => {
    assert.equal(values.length, dimensions)
    assert.ok(values.every(Number.isFinite))
    const length = Math.sqrt(values.reduce((sum, value) => sum + value * value, 0))
    assert.ok(Number.isFinite(length) && length > 0)
    return values.map((value) => value / length)
  })
}

const listingVectors = await embed(fixture.listings.map(({ title, category }) => `title: ${title} | text: ${category}`))
const queryVectors = await embed(queries.map(({ query }) => `task: search result | query: ${query.trim().toLowerCase()}`))
const rankings = queries.map((query, index) => ({
  ...query,
  ranked: fixture.listings.map(({ id }, listingIndex) => ({
    id,
    score: queryVectors[index].reduce((sum, value, dimension) => sum + value * listingVectors[listingIndex][dimension], 0),
  })).sort((left, right) => right.score - left.score || left.id - right.id),
}))

function evaluate(rows, cutoff) {
  let hits = 0
  let returned = 0
  let relevantReturned = 0
  let relevantTotal = 0
  for (const row of rows) {
    const suggestions = row.ranked.filter(({ score }) => score >= cutoff).slice(0, 20)
    if (suggestions.slice(0, 3).some(({ id }) => row.relevantIds.includes(id))) hits++
    returned += suggestions.length
    relevantReturned += suggestions.filter(({ id }) => row.relevantIds.includes(id)).length
    relevantTotal += row.relevantIds.length
  }
  return { hits, returned, relevantReturned, f1: 2 * relevantReturned / (returned + relevantTotal) }
}

// Select the cutoff on calibration queries only. Retain the maximum top-three hit
// count, then favor relevant suggestions across the full returned list.
const split = fixture.calibration.length
const calibration = rankings.slice(0, split)
const holdout = rankings.slice(split)
const best = Array.from({ length: 201 }, (_, index) => (index - 100) / 100)
  .map((cutoff) => ({ cutoff, ...evaluate(calibration, cutoff) }))
  .sort((left, right) => right.hits - left.hits || right.f1 - left.f1 || right.cutoff - left.cutoff)[0]
const baselineCutoff = Number(process.env.TS10_BASELINE_CUTOFF ?? settings.MinimumSimilarity ?? 0.35)
const baseline = evaluate(rankings, baselineCutoff)
const final = evaluate(rankings, best.cutoff)
console.log(JSON.stringify({
  model, dimensions, baselineCutoff, baseline, cutoff: best.cutoff, calibration: best,
  holdout: evaluate(holdout, best.cutoff), final,
  queries: rankings.map(({ query, relevantIds, ranked }, index) => ({
    query, relevantIds, split: index < split ? 'calibration' : 'holdout',
    topThree: ranked.filter(({ score }) => score >= best.cutoff).slice(0, 3)
      .map(({ id, score }) => ({ id, score: Number(score.toFixed(5)) })),
  })),
}, null, 2))
if (final.hits < 24) process.exitCode = 1
