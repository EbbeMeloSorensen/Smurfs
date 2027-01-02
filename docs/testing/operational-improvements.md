# Photo operations acceptance

The baseline is 71b2aae. Run against disposable sources, separate profiles and paired test catalogs. Windows saved credential verification remains deferred. Linux credential tests require Linux. The prior full baseline had 340 .NET passes, one Windows credential failure and eight Linux skips, plus 102 WebClient passes.

| Requirement | Acceptance | Evidence to collect |
| --- | --- | --- |
| R1 | A01–A06 | Fresh layout, legacy rejection, both providers |
| R2 | A07–A13 | Metadata classification, exports and registered evidence |
| R3 | A14–A17 | Verified and damaged duplicate pairs |
| R5 | A18–A26 | Complete subtrees, protected roots, incomplete reads |
| R4 | A27–A38 | Physical ownership and interruption at each destructive boundary |
| R6 | A39–A62 | Preview, atomic conflict, replay, history, browser selection |
| R7 | A63–A76 | Membership, merges, historical views and placement |
| Integrated | A77–A86 | Clean walkthrough, recovery, builds, backups and documentation |

I01 identified persisted managed paths, registration validation, backup paths, recovery and browser path projections as layout dependencies. Preserve independent source names and collection IDs. Keep diagnostic evidence in occurrence metadata. Bulk changes need durable replay data and version associations on both providers. Never infer permission to remove a file solely from a checkpoint.

R3 · A14–A17. PhotoIntegritySeparatesWarningsAndCandidates checks registeredOriginal and additionalCopy. Only the latter can be a removal candidate. Retain both if verification is incomplete.

R5 · A18–A26. Directory rows distinguish coveredByParent, registeredRoot and removalRecommended. Count coveredFiles once. Empty subtrees with no unexamined contents qualify separately. Human sizes use decimal units. Exports retain bytes.

R6 · A39–A62. BulkApprovals exercises two archives, a missing confirmation, replay, operation lookup and a stale selection. Format 10 stores operation receipts alongside registration receipts. Provider migration checks cover both models.

R1, R4, R6 and R7. Both SQLite and PostgreSQL passed an isolated walkthrough covering initialization, import, folder preview and apply, retry, verified relocation, directory cleanup, check, source assessment, export, clear, disaster recovery and replay after restore. The source bytes remained intact. The UI suite covers explicit confirmation and merge consent. RecoversBatchRelocation exercises durable stages including Removing, Staged and Removed.

Release verification ran 349 .NET tests successfully. Eight Linux-only tests were skipped on Windows and the deferred Windows credential round trip was excluded. A concurrent file adapter test failed once in Debug and passed in isolation and in Release. The production WebClient walkthrough in Chrome exercised a folder rename followed by a description append. These checks cover representative scenarios. Operator acceptance remains separate.
