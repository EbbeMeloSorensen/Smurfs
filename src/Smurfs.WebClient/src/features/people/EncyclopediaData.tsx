import React, { useRef, useState } from "react";
import { Link, useLocation } from "react-router-dom";
import { Button, Form, Header, Message, Segment, Table } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { NativeImportReport } from "../../app/models/encyclopedia";
import EncyclopediaDataCheck from "./EncyclopediaDataCheck";

const collections = {
    people: "People",
    personVersions: "Person versions",
    personRelations: "Person relations",
    personRelationVersions: "Person relation versions"
} as const;

export default function EncyclopediaData() {
    const { search } = useLocation();
    const [file, setFile] = useState<File>();
    const [report, setReport] = useState<NativeImportReport>();
    const [importErrors, setImportErrors] = useState<string[]>([]);
    const [pending, setPending] = useState<"validate" | "restore">();
    const inFlight = useRef(false);
    const [exporting, setExporting] = useState(false);
    const [exportFailed, setExportFailed] = useState(false);
    const canRestore = report?.dryRun && !report.targetNotEmpty && report.issues.length === 0;

    async function download() {
        setExporting(true);
        setExportFailed(false);
        try {
            const json = await agent.Encyclopedia.exportJson();
            const url = URL.createObjectURL(json);
            const link = document.createElement("a");
            link.href = url;
            link.download = "encyclopedia.json";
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
        if (dryRun) setReport(undefined);
        setImportErrors([]);
        try {
            const result = await agent.Encyclopedia.importJson(file, dryRun);
            if ("received" in result) {
                setReport(result);
            } else {
                setReport(undefined);
                const issues = Object.entries(result.errors ?? {}).flatMap(([path, messages]) =>
                    messages.map(message => path === "$" ? message : `${path}: ${message}`));
                setImportErrors(issues.length ? issues : [result.title || "Unable to read the snapshot."]);
            }
        } catch {
            setReport(undefined);
            setImportErrors([dryRun ? "Unable to validate the file." : "Unable to restore the Encyclopedia."]);
        } finally {
            inFlight.current = false;
            setPending(undefined);
        }
    }

    return (
        <>
            <Link to={{ pathname: "/people", search }}>Back to People</Link>
            <Header as="h1">Encyclopedia data</Header>
            <Segment>
                <Header as="h2">Export</Header>
                <Button type="button" onClick={download} loading={exporting} disabled={exporting}>Export JSON</Button>
                {exportFailed && <Message negative role="alert" content="Unable to download the Encyclopedia export." />}
            </Segment>
            <Segment>
                <Header as="h2">Import</Header>
                <p>Restore a native JSON export into an empty Encyclopedia.</p>
                <Form onSubmit={() => importFile(true)}>
                    <Form.Field>
                        <label htmlFor="encyclopedia-file">Import JSON</label>
                        <input id="encyclopedia-file" type="file" accept=".json,application/json" disabled={!!pending}
                            onChange={event => {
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
                        <Table compact definition>
                            <caption>Rows in the selected file</caption>
                            <Table.Body>
                                {(Object.keys(collections) as (keyof typeof collections)[]).map(collection => (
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
                            <Message negative role="alert" content="The Encyclopedia must be empty before you can restore this file." />
                        )}
                        {report.restored ? <Message positive role="status" content="Encyclopedia restored." /> :
                            canRestore && <Message positive role="status" content="Validation passed. The file is ready to restore." />}
                    </>
                )}
                <Button primary type="button" style={{ marginTop: "1rem" }} onClick={() => importFile(false)}
                    disabled={!canRestore || !!pending} loading={pending === "restore"}>Restore Encyclopedia</Button>
            </Segment>
            <EncyclopediaDataCheck />
        </>
    );
}
