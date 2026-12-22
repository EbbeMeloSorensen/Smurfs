import React, { useState } from "react";
import { Link } from "react-router-dom";
import { Button, Header, Message, Segment, Table } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { DataScope, DataCheckFinding, DataCheckReport } from "../../app/models/encyclopedia";

function recordLink(finding: DataCheckFinding) {
    if (finding.placeId) return <Link to={`/places/${finding.placeId}`}>{finding.recordName}</Link>;
    if (finding.photoId) return <Link to={`/photos/${finding.photoId}`}>{finding.recordName}</Link>;
    if (finding.termId) return <Link to={`/glossary/${finding.termId}`}>{finding.recordName}</Link>;
    if (!finding.personId) return finding.recordName;
    if (finding.profileOn) {
        const search = new URLSearchParams({ profileOn: finding.profileOn });
        return <Link to={{ pathname: `/people/${finding.personId}`, search: `?${search}` }}>{finding.recordName}</Link>;
    }
    return <Link to={`/people/${finding.personId}/lifeline`}>{finding.recordName}</Link>;
}

export default function EncyclopediaDataCheck({ scope }: { scope: DataScope }) {
    const includePeople = scope === "People" || scope === "Entire";
    const [report, setReport] = useState<DataCheckReport>();
    const [checking, setChecking] = useState(false);
    const [failed, setFailed] = useState(false);

    async function check() {
        setChecking(true);
        setFailed(false);
        setReport(undefined);
        try {
            setReport(await agent.Encyclopedia.check(scope));
        } catch {
            setFailed(true);
        } finally {
            setChecking(false);
        }
    }

    return (
        <Segment>
            <Header as="h2">Data checks</Header>
            <Button type="button" disabled={checking} loading={checking} onClick={check}>Check data</Button>
            {failed && <Message negative role="alert" content="Unable to check Encyclopedia data." />}
            {report && (
                <>
                    <p style={{ marginTop: "1rem" }}>
                        {includePeople && <>Checked {report.people} people, {report.personVersions} person versions, {report.relations} relations,
                        and {report.relationVersions} relation versions.</>}
                        {(scope === "Glossary" || scope === "Entire") && <> Checked {report.terms} terms, {report.termVersions} term versions,
                        {" "}{report.termRelations} term relation{report.termRelations === 1 ? "" : "s"} and{" "}
                        {report.termRelationVersions} term relation version{report.termRelationVersions === 1 ? "" : "s"}.</>}
                        {(scope === "Places" || scope === "Entire") && <> Checked {report.places} places and {report.placeVersions} place versions.</>}
                        {(scope === "Photos" || scope === "Entire") && <> Checked {report.photos} photos and {report.photoVersions} photo versions.</>}
                    </p>
                    {report.findings.length === 0 ? <Message positive role="status" content="No violations found." /> :
                        <Table compact>
                            <caption>{report.findings.length} {report.findings.length === 1 ? "violation" : "violations"}</caption>
                            <Table.Header>
                                <Table.Row>
                                    <Table.HeaderCell>Record</Table.HeaderCell>
                                    <Table.HeaderCell>Issue</Table.HeaderCell>
                                    {includePeople && <Table.HeaderCell>Valid intervals</Table.HeaderCell>}
                                </Table.Row>
                            </Table.Header>
                            <Table.Body>
                                {report.findings.map((finding, index) => (
                                    <Table.Row key={index}>
                                        <Table.Cell>
                                            {recordLink(finding)}
                                            {finding.rule.startsWith("termRelation.") && finding.intervals.map(version =>
                                                <div key={version.archiveId}><small>Version ID {version.archiveId}</small></div>)}
                                            {finding.relationId && <div><small>Relation ID {finding.relationId}</small></div>}
                                        </Table.Cell>
                                        <Table.Cell title={finding.rule}>{finding.message}</Table.Cell>
                                        {includePeople && <Table.Cell>
                                            {!finding.rule.startsWith("termRelation.") && finding.intervals.map(interval => (
                                                <div key={interval.archiveId} title={interval.archiveId}>
                                                    {interval.validFrom ?? "Unknown"} to {
                                                        interval.validTo === "9999-12-31" ? "Open-ended" : interval.validTo ?? "Unknown"}
                                                </div>
                                            ))}
                                        </Table.Cell>}
                                    </Table.Row>
                                ))}
                            </Table.Body>
                        </Table>}
                </>
            )}
        </Segment>
    );
}
