# Photo release acceptance

Use fresh profiles, generated images, disposable databases on both providers and separate roots. Never test destructive scenarios against a personal collection. Record the commit, OS, SDK, database version, command outcome and any skipped steps for each row. A green component test alone does not close an end-to-end scenario.

1. Build the solution in Release. Run `dotnet test Smurfs.sln -c Release` and the WebClient test suite. Publish API and console, deploy the fresh production WebClient into the staged API and verify the served script hashes.
2. Follow [First import](../photo-start.md), [Operations](../photo-operations.md) and the [technical tutorial](../api-console-guide.md). Compare API, console and browser. IT-166 checks help and command retirement.
3. Use the PhotoAssetApiTests configuration, pairing and selection cases for T01–T03 and T17–T19. Compare inventory, capture dates, placement, reports and import cases for T04–T05, T08–T11 and T20. Cross-check integrity, review and cleanup for T12–T13 and T26.
4. Exercise provider migrations and catalog round trips for T06 and T21–T23. Compare WebClient edits with history and pending placement for T07. Run inspection and recovery cases for T09 and T24–T26. Use relocation and batch relocation tests for T14–T15 and T27–T30.
5. Check the [upgrade procedure](../photo-upgrade.md), render diagrams, validate traceability and build DocFX with warnings treated as errors. Keep the release open for failed or unverified rows.

| ID | Observable acceptance criteria | Plan coverage |
| --- | --- | --- |
| T01 | Inspect offline with saved root and environment override. Show effective value and origin without secrets. Reset endpoint A. Endpoint B, credentials and catalog remain unchanged. | B1 |
| T02 | Add two sources, switch and clear default, rebind a moved source, rename from another client and reconnect. IDs and old provenance survive. Reject root overlap and same-folder aliases. | B1–B2 |
| T03 | Scan a parent with and without recursion, then a selected child. Import the child and rescan the parent recursively. The same file is already recorded under its complete relative path. Reject traversal and linked escapes. | B2–B5 |
| T04 | Use missing, invalid, matching, conflicting and partial dates. Verify accepted precision, retained evidence, warnings and UnknownYear. A supplied year overrides conflicts on new registrations without prompting. | B3–B4 |
| T05 | Supply a single descriptive folder, omit it, and try invalid names. Verify deterministic collision suffixes. A previously registered image with a different accepted year or folder retains both. | B2–B4 |
| T06 | Migrate flat repositories, load existing backups and round-trip new history through backup/restore. Verify SQLite and PostgreSQL independently. Confirm no image relocation occurs during migration. | B2, B6 |
| T07 | Edit a year, refine a date within one year, add, rename and clear a folder. Preserve older versions. Check pending placement and reject stale edits. | B6 |
| T08 | Compare text, full CSV and JSON counts, including Unicode, commas, quotes, spreadsheet-sensitive fields and unsupported files. Verify progress separation and exit codes 0–4 across the suite. | B3, B7 |
| T09 | Interrupt before copy, after publication and after server commit. Confirm receipt replay safety, journal compatibility, correct resume advice and exit 4 on a corrupt or incompatible checkpoint. | B7 |
| T10 | Import the three-GIF fixture. Expect two new originals and three occurrences. Repeat with zero new copies or occurrences. Add an identical photograph under another collection and record only provenance. | B4 |
| T11 | Simulate low disk space, a source changing mid-copy, token expiry and a competing writer. Preserve completed files, avoid overwrites and recover consistently. | B4, B7 |
| T12 | Test verified, changed, missing, misplaced, duplicate, inaccessible and unknown repository files. A duplicate alone warns. No duplicate is removable when the registered original fails verification. | B5 |
| T13 | Mix eligible files with a hidden sidecar, unexamined child, hard link, modified source and missing original. No whole-directory clearance. A fully verified subtree qualifies. Manual source removal leaves provenance intact. | B5 |
| T14 | Correct 1975 to 1973 with a descriptive folder. Preview makes no changes. Apply verifies the registered new location, retires the superseded file and preserves history. Repeat yields no additional copy. | B6 |
| T15 | Interrupt filtered batch relocation, lose an API response and simulate a concurrent WebClient correction. Reconcile placement, avoid stale writes, preserve uncertain copies and retry only outstanding work. | B6–B7 |
| T16 | Follow the revised operator guide on a clean environment. Check all 18 verbs, retired verbs, help and export examples. Compare API, console and WebClient results. Validate the documentation build, traceability and regression suite. | B1–B7 |
| T17 | Initialize an empty pair. Interrupt between stores and retry. Confirm a single stable GUID and no accidental replacement. Reconnect after a disk move and run integrity checks. | D1 |
| T18 | Swap database at the same endpoint after preview. Reject managed writes. Test a wrong root override, corrupt marker and controlled legacy adoption. Local inspection must distinguish unchecked and verified. | D1 |
| T19 | Reject equal, parent and child source paths in either order. Accept siblings. Load legacy conflicts without losing data, block affected writes and clearance, remove one binding and verify retained history. | D2 |
| T20 | Preview and import year-only, evidence-only, matching, conflicting and invalid-date cases. Compare CSV, first version, retry and historical WebClient display. Reimport a known asset without changing its evidence. | D3 |
| T21 | Round-trip Photos and Entire independently with unused source names, unnamed occurrences, receipts and pending folder changes. Reject invalid references and duplicate normalized names without partial writes. | D4 |
| T22 | Restore the same backup for recovery and independent testing. Only recovery retains active pairing. Prove the clone cannot write production originals and verify separate pairing on a disposable copy. | D1, D4 |
| T23 | Clear Photos and Entire in disposable environments. Verify complete logical removal, retained files and bindings, scope isolation and restore into empty targets. A format 8 restore invents no names or receipts. | D4 |
| T24 | Inspect locally with API stopped, then online with rejected credentials, a confirmed receipt and a mismatched repository. Verify no mutations, no exposed secrets, actionable status and appropriate exit codes. | D5 |
| T25 | Interrupt between items and during a copy. Recover selection and quoted options including evidence with apostrophes. Exercise a legacy checkpoint lacking parameters. Never invent a resume command. | D5 |
| T26 | Recognize root marker and valid administrative files. Flag unexpected contents and legacy pending state. Confirm only one writer can proceed and no incomplete assessment clears a source. | D5 |
| T27 | Stop before copying, after destination verification and after server commit. Verify reuse, receipt-independent placement reconciliation, no overwritten originals and retention of both valid copies. | D6 |
| T28 | Interrupt after 275 of 450 moves. Make ten more eligible and resolve five of the remaining 175. Show 180 currently eligible, preserve the original counts and require explicit apply. | D6 |
| T29 | Mix missing and changed assets with valid ones. Exclude individual preflight failures, finish valid work, report exit 1 and close the completed batch. Interrupt a write separately and prove further writes stop. | D6 |
| T30 | Change a desired folder and year during interruption. Reconcile the old request before replanning, respect the newest version, and retain extra copies for check-photos. Test cancellation (3) and unresolved recovery (4). | D6 |
