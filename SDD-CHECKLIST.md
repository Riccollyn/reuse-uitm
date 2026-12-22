# ReUse@UiTM SDD verification checklist

## Verified locally

- [x] Razor student and admin workflow coverage (TS-26 core).
- [x] Transaction rollback and competing exchange reservation (TS-12 and TS-18).
- [x] Dashboard calculations against a controlled data fixture (TS-20).
- [x] TS-22 local access controls and privacy. Ran `npm --prefix frontend run test:ts22` against the isolated MySQL acceptance schema. Guest and unrelated-student access was denied where required. Denied writes left records unchanged. A Razor write without an antiforgery token was rejected. Public responses omitted fixture account emails and credential fields. Razor rendered user-supplied markup as text.
- [x] TS-22 Gemini API-key non-disclosure. Re-ran the MySQL acceptance suite with a synthetic Gemini key configured. It stayed out of the checked Razor and API response bodies, response headers, and app logs. The Gemini call used a loopback-only proxy to exercise the provider-unavailable log path.
- [x] NFR-07 Gemini data minimization and logging. Ten representative search and indexing tests passed with a recording transport. Tested contact and credential patterns were excluded, unrelated transaction data stayed out of outbound bodies and logs, and the synthetic key appeared only in the outbound authentication header. The provider-error test verified that the app logs the status without logging the error body.
- [x] TS-23 local load check with 200 listings and 10 concurrent clients. All 40 requests passed. P95 was 35 ms for catalogue and 14 ms for search.
- [x] TS-24 local MySQL backup and restore drill. All seven checked tables matched after restore.
- [x] TS-08 controlled ranking check. With a simulated Gemini response, semantic search ranked by cosine similarity, broke ties by listing ID, excluded below-cutoff results and ineligible vectors/listings, and kept keyword search available.
- [x] TS-08 live Gemini smoke test. The local MySQL-backed preview refreshed nine listing embeddings with the configured key. The search for `engineering mathematics textbooks` returned HTTP 200 with `X-Search-Mode: semantic` and six results.
- [x] TS-09 controlled fallback check. All 20 cases returned the expected keyword results within 8 seconds (slowest 5.116 seconds). Covered the configured 5-second HTTP timeout, provider error, quota rejection, malformed vectors, and no useful matches. The test used the catalogue service, an isolated in-memory database, and a simulated Gemini transport.
- [x] TS-10 live Gemini relevance and cutoff calibration. Created a synthetic catalogue of 18 listings and 30 labelled queries. Selected the 0.66 cutoff on 12 calibration queries, then evaluated on 18 held-out queries. Live Gemini vectors achieved 12/12 on calibration and 17/18 on holdout, for 29/30 overall against the SDD target of 24/30 with a relevant item in the top three. The former 0.35 cutoff hit 30/30 but returned 540 suggestions, compared with 38 at 0.66. See [reference fixture](frontend/fixtures/ts10-reference.json) and [per-query results](frontend/fixtures/ts10-results.json). Re-run with `node frontend/acceptance-ts10.mjs` and a local `Gemini__ApiKey`.
- [x] Cloud staging deployed on the Railway Free plan without a payment method. The [Razor staging catalogue](https://reuse-uitm.up.railway.app/items) runs over HTTPS and uses a private MySQL service with a persistent volume and a dedicated application database user.
- [x] Staging HTTPS verification. Applied MySQL migrations and checked signup, sign-in, listing publication, photo retrieval, a student request and acceptance, and admin report resolution and audit with synthetic accounts. Verified access controls and secure authentication cookies. Retrieved the same listing and byte-identical photo after restarting MySQL and Razor. Staging stores photos in MySQL to use the single persistent volume included in the Free plan.
- [x] Staging sign-in survives container replacement. The original HTTPS admin cookie authenticated the same account on a newly deployed container. ASP.NET Core stores the key ring in private MySQL and protects it with a staging-only certificate.
- [x] Cloud Gemini verified on Railway Free with the confirmed Google AI Studio Free-tier key. Searching for `notebook` returned HTTP 200 in semantic mode, included Notebook, and rendered live suggestions on the staging Razor Item List.
- [x] TS-24 operational staging backup and photo restore. A Windows task runs daily at 03:00 local time under the signed-in account and saves an encrypted dump of private staging MySQL. A Task Scheduler run completed with code 0. Restored all nine tables into a scratch local schema and verified the uploaded photo byte-for-byte. The PC and Windows session must be available for future runs.

## Pending verification and deployment

- [ ] TS-25 cross-browser, keyboard, and usability checks.
- [ ] Confirm remaining SDD alignment for explicit row locking, schema and service boundaries, student eligibility, and retention.
