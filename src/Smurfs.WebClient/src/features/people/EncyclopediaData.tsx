import React, { useRef, useState } from "react";
import { Button, Form, Header, Icon, Message, Segment, Table } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { DataScope, RestorePurpose, NativeImportReport } from "../../app/models/encyclopedia";
import EncyclopediaDataCheck from "./EncyclopediaDataCheck";

const scopes = {
    Entire: { label: "Entire Encyclopedia", phrase: "CLEAR ENCYCLOPEDIA", file: "encyclopedia.json",
        includes: "people, person relations, glossary terms, term relations, places, photo registrations, assets, import sources and all their history" },
    People: { label: "People", phrase: "CLEAR PEOPLE", file: "people.json",
        includes: "people, relations and their history" },
    Glossary: { label: "Glossary", phrase: "CLEAR GLOSSARY", file: "glossary.json",
        includes: "glossary terms, term relations and their history" },
    Places: { label: "Places", phrase: "CLEAR PLACES", file: "places.json",
        includes: "places and their history" },
    Photos: { label: "Photos", phrase: "CLEAR PHOTOS", file: "photos.json",
        includes: "photo registrations, their history, assets and import sources" }
} as const;

const collections = {
    people: "People",
    personVersions: "Person versions",
    personRelations: "Person relations",
    personRelationVersions: "Person relation versions",
    terms: "Terms",
    termVersions: "Term versions",
    termRelations: "Term relations",
    termRelationVersions: "Term relation versions",
    places: "Places",
    placeVersions: "Place versions",
    photos: "Photos",
    photoVersions: "Photo versions",
    photoAssets: "Photo assets",
    photoImportSources: "Photo import sources"
} as const;

export default function EncyclopediaData() {
    const [scope, setScope] = useState<DataScope>("People");
    const { label, phrase, file: filename, includes } = scopes[scope];
    const visibleCollections = (Object.keys(collections) as (keyof typeof collections)[]).filter(key => {
        if (scope === "Entire") return true;
        if (key.startsWith("term")) return scope === "Glossary";
        if (key === "places" || key === "placeVersions") return scope === "Places";
        if (key.startsWith("photo")) return scope === "Photos";
        return scope === "People";
    });
    const withPhotos = scope === "Photos" || scope === "Entire";
    const [purpose, setPurpose] = useState<RestorePurpose>();
    const [file, setFile] = useState<File>();
    const [report, setReport] = useState<NativeImportReport>();
    const [importErrors, setImportErrors] = useState<string[]>([]);
    const [pending, setPending] = useState<"validate" | "restore" | "clear">();
    const inFlight = useRef(false);
    const [exporting, setExporting] = useState(false);
    const [exportFailed, setExportFailed] = useState(false);
    const [confirmation, setConfirmation] = useState<string>();
    const [clearStatus, setClearStatus] = useState<"success" | "failure">();
    const [checkRevision, setCheckRevision] = useState(0);
    const canRestore = (!withPhotos || !!purpose) && report?.dryRun && !report.targetNotEmpty && report.issues.length === 0;

    async function download() {
        setExporting(true);
        setExportFailed(false);
        try {
            const json = await agent.Encyclopedia.exportJson(scope);
            const url = URL.createObjectURL(json);
            const link = document.createElement("a");
            link.href = url;
            link.download = filename;
            document.body.appendChild(link);
            try {
                link.click();
            } finally {
                link.remove();
                window.setTimeout(() => URL.revokeObjectURL(url), 1000);
            }
        } catch {
            setExportFailed(true);
        } finally {
            setExporting(false);
        }
    }

    async function importFile(dryRun: boolean) {
        if (!file || inFlight.current || (!dryRun && !canRestore)) return;
        inFlight.current = true;
        setPending(dryRun ? "validate" : "restore");
        setClearStatus(undefined);
        setConfirmation(undefined);
        if (dryRun) setReport(undefined);
        setImportErrors([]);
        try {
            const result = !dryRun && withPhotos
                ? await agent.Encyclopedia.importJson(file, false, scope, purpose)
                : await agent.Encyclopedia.importJson(file, dryRun, scope);
            if ("received" in result) {
                setReport(result);
                if (result.restored) setCheckRevision(revision => revision + 1);
            } else {
                setReport(undefined);
                const issues = Object.entries(result.errors ?? {}).flatMap(([path, messages]) =>
                    messages.map(message => path === "$" ? message : `${path}: ${message}`));
                setImportErrors(issues.length ? issues : [result.title || "Unable to read the snapshot."]);
            }
        } catch {
            setReport(undefined);
            setImportErrors([dryRun ? "Unable to validate the file." : "Unable to restore the selected data."]);
        } finally {
            inFlight.current = false;
            setPending(undefined);
        }
    }

    async function clearEncyclopedia() {
        if (confirmation !== phrase || inFlight.current) return;
        inFlight.current = true;
        setPending("clear");
        setClearStatus(undefined);
        setReport(undefined);
        setImportErrors([]);
        try {
            await agent.Encyclopedia.clear(scope);
            setConfirmation(undefined);
            setCheckRevision(revision => revision + 1);
            setClearStatus("success");
        } catch {
            setClearStatus("failure");
        } finally {
            inFlight.current = false;
            setPending(undefined);
        }
    }

    return (
        <>
            <Header as="h1">Data tools</Header>
            <Segment color="teal">
                <Form>
                    <Form.Field>
                        <label htmlFor="data-scope">Scope</label>
                        <select id="data-scope" value={scope} disabled={!!pending || exporting}
                            onChange={event => {
                                setPurpose(undefined);
                                setScope(event.target.value as DataScope);
                                setReport(undefined);
                                setImportErrors([]);
                                setClearStatus(undefined);
                                setConfirmation(undefined);
                                setExportFailed(false);
                            }}>
                            {Object.entries(scopes).map(([key, option]) =>
                                <option key={key} value={key}>{option.label}</option>)}
                        </select>
                    </Form.Field>
                </Form>
                <p style={{ marginTop: "0.75em" }}>Includes {includes}.</p>
                {(scope === "Photos" || scope === "Entire") &&
                    <p>Photo backups include file paths and metadata. Back up the image files separately.
                        Clearing registrations leaves the files on disk. It removes all photo history, source names, receipts and the repository pairing. Local settings and markers remain.</p>}
            </Segment>
            <Segment>
                <Header as="h2">Export</Header>
                <Button type="button" onClick={download} loading={exporting} disabled={exporting}>Export JSON</Button>
                {exportFailed && <Message negative role="alert" content="Unable to download the Encyclopedia export." />}
            </Segment>
            <Segment>
                <Header as="h2">Import</Header>
                <p>Choose a JSON export for {label}. The selected scope must be empty before restoring.</p>
                <Form onSubmit={() => importFile(true)}>
                    <Form.Field>
                        <label htmlFor="encyclopedia-file">Import JSON</label>
                        <input id="encyclopedia-file" type="file" accept=".json,application/json" disabled={!!pending}
                            onChange={event => {
                                setPurpose(undefined);
                                setFile(event.currentTarget.files?.[0]);
                                setReport(undefined);
                                setImportErrors([]);
                            }} />
                    </Form.Field>
                    <Button type="submit" disabled={!file || !!pending} loading={pending === "validate"}>Validate file</Button>
                </Form>
                {importErrors.length > 0 && <Message negative role="alert" list={importErrors} />}
                {report && (
                    <>
                        {withPhotos && <>
                            <p>Backup repository ID {report.backupRepositoryId ?? "unavailable"}. Named sources {report.received.photoSourceCollections ?? 0},
                                unnamed sources {report.received.unnamedPhotoSourceIds ?? 0}, receipts {report.received.photoRegistrationReceipts ?? 0},
                                bulk operations {report.received.photoBulkReceipts ?? 0}.</p>
                            {report.missingPhotoCatalog && <Message warning role="alert"
                                content="This legacy backup lacks repository identity, source names and registration receipts. Restore leaves the catalog unpaired." />}
                            {report.dryRun && <label>Restore purpose
                                <select disabled={!!pending} value={purpose ?? ""} onChange={event =>
                                    setPurpose((event.target.value || undefined) as RestorePurpose | undefined)}>
                                    <option value="">Choose a purpose</option>
                                    <option value="DisasterRecovery">Disaster recovery — retain the original pairing if available</option>
                                    <option value="IndependentCopy">Independent copy — start unpaired</option>
                                </select>
                            </label>}
                            {report.restored && <p>{report.restorePairing ? "Original pairing restored. Verify the repository marker."
                                : "Catalog unpaired. Adopt a verified, separate repository before file operations."}</p>}
                        </>}
                        {report.legacyEntire && <Message warning role="alert"
                            content="This older backup contains no Places. Export any existing places before clearing the Encyclopedia." />}
                        {report.missingPhotos && <Message warning role="alert"
                            content="This older backup contains no Photos. Export existing photo registrations before clearing the Encyclopedia." />}
                        {report.missingPhotoAssets && <Message warning role="alert"
                            content="This older backup contains no managed photo assets or import sources. Export current data before clearing Photos." />}
                        <Table compact definition>
                            <caption>Rows in the selected file</caption>
                            <Table.Body>
                                {visibleCollections.map(collection => (
                                    <Table.Row key={collection}>
                                        <Table.Cell as="th" scope="row">{collections[collection]}</Table.Cell>
                                        <Table.Cell>{report.received[collection]}</Table.Cell>
                                    </Table.Row>
                                ))}
                            </Table.Body>
                        </Table>
                        {report.issues.length > 0 && (
                            <Message negative role="alert" header="Validation issues" list={report.issues.map(issue => {
                                const collection = collections[issue.collection as keyof typeof collections] ?? issue.collection;
                                const row = issue.row === null ? "" : `, row ${issue.row}`;
                                return `${collection}${row}: ${issue.message}`;
                            })} />
                        )}
                        {report.targetNotEmpty && (
                            <Message negative role="alert" content={`${label} must be empty before you can restore this file.`} />
                        )}
                        {report.restored ? <Message positive role="status" content={`${label} restored.`} /> :
                            canRestore && <Message positive role="status" content="Validation passed. The file is ready to restore." />}
                    </>
                )}
                <Button primary type="button" style={{ marginTop: "1rem" }} onClick={() => importFile(false)}
                    disabled={!canRestore || !!pending} loading={pending === "restore"}>Restore {label}</Button>
            </Segment>
            <EncyclopediaDataCheck key={scope + checkRevision} scope={scope} />
            <Segment>
                <Header as="h2">Clear data</Header>
                <p>Permanently delete all {includes}. This cannot be undone.</p>
                {clearStatus === "success" && (
                    <Message positive style={{ paddingRight: "3.5em" }}>
                        <p role="status">{file
                            ? `${label} cleared. Validate the selected file again before restoring.`
                            : `${label} cleared.`}</p>
                        <button className="ui basic icon button" type="button" aria-label="Dismiss success message"
                            style={{ position: "absolute", top: "0.5em", right: "0.5em", margin: 0 }}
                            onClick={() => setClearStatus(undefined)}>
                            <Icon name="close" />
                        </button>
                    </Message>
                )}
                {clearStatus === "failure" && <Message negative role="alert" content={`Unable to confirm that ${label} was cleared.`} />}
                {confirmation === undefined ? (
                    <Button type="button" negative disabled={!!pending} onClick={() => {
                        setClearStatus(undefined);
                        setConfirmation("");
                    }}>Clear {label}</Button>
                ) : (
                    <Form onSubmit={clearEncyclopedia}>
                        <Form.Field>
                            <label htmlFor="encyclopedia-clear-confirm">Type {phrase} to confirm</label>
                            <input id="encyclopedia-clear-confirm" value={confirmation} autoComplete="off"
                                disabled={!!pending} onChange={event => setConfirmation(event.target.value)} />
                        </Form.Field>
                        <div className="person-actions">
                            <Button negative type="submit" disabled={confirmation !== phrase || !!pending}
                                loading={pending === "clear"}>Confirm clear</Button>
                            <Button type="button" disabled={!!pending} onClick={() => setConfirmation(undefined)}>Cancel</Button>
                        </div>
                    </Form>
                )}
            </Segment>
        </>
    );
}
