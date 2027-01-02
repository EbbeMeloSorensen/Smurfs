# Upgrading photo management

**Layout break.** Only `Photos/YYYY` and `Photos/UnknownYear` with one optional descriptive folder are supported. There is no conversion from `Originals`. Preserve old files and backups separately. Start a fresh paired root and empty photo catalog, then reimport from the sources. Adoption below applies only to unmarked collections already using the supported layout.

Stop writers and inspect pending operations before upgrading. Keep the old binaries, a consistent database backup, an independent copy of the complete repository including hidden state and a copy of each workstation profile. Record the endpoint, source IDs and paths. Rehearse on isolated copies before changing production.

## Change scripts first

Retired commands return 2 with guidance on stderr. They perform no work.

| Previous command | Replacement |
| --- | --- |
| `list-sources` | `inspect-configuration` for endpoint, root and bindings. Add `--online` for verification. |
| `copy-photos` | Preview with `inventory-photos` then use authenticated `import-photos` with a named source or stable source ID. There is no standalone offline copy step. |
| `cleanup-photos` | `list-removable-photos` for manual review. No automatic deletion. |
| `relocate-photo` | `relocate-photos --asset-id GUID` for one asset. Without filters the scope expands to pending assets. Review before adding `--apply`. |

Scanning now defaults to direct files. Add `--recursive` deliberately to inventory, import and removal review. Replace text parsing with CSV or JSON Lines. Handle cancellation and blocked recovery separately. See the [command reference](api-console-reference.md).

## Upgrade and reconnect

1. Deploy matching API, console and newly built WebClient. Verify the served index references the current build's scripts. The API migrates the configured database on startup. Review startup logs and verify the provider before writing. Migration leaves existing image paths in place.
2. Run `inspect-configuration`. Keep the marker and `.smurfs` with a moved root. Reconnect using `configure-repository --root PATH`. Use `initialize-repository` only for an empty pair. Never replace a mismatched marker.
3. For an unmarked collection with an unpaired catalog run `check-photos --legacy --repository-root PATH`. Resolve all discrepancies including extras. Run `configure-repository --root PATH --adopt` to recheck and pair. Preserve old unnamed collection IDs with `add-source --name Inbox --folder PATH --source-id GUID`. Remove overlapping bindings and rebind disjoint roots.
4. Verify `inspect-configuration --online`, `inspect-recovery --online` and `check-photos`. Compare a sample against WebClient provenance. Preview the next batch before resuming imports.

## Restore and rollback

Format 10 Photos and Entire exports include bulk operation receipts, names, unnamed IDs, registration receipts, versioned folder preferences and available repository identity. Older exports can lack catalog data. Format 8 supplies no invented names, receipts or pairing. Validate the selected scope and omissions first. Restore needs an empty target scope. Clearing Photos removes the complete photo catalog including unused names and pairing. Entire also clears other scopes. Neither restores nor clears local files, bindings or credentials.

Use **DisasterRecovery** to restore the original pairing with its matching physical backup. Use **IndependentCopy** for a test database and a separate unmarked copy of originals. Adopt that copy to assign a fresh identity. Never point a clone at production files. See [HTTP validation and restore](behavioral/http-api.md#photo-catalog-recovery).

If verification fails, stop writes and preserve diagnostics. Roll back binaries, database and matching filesystem snapshot together. Recheck pairing and integrity before allowing writes.
