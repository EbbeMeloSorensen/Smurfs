import React, { useEffect, useState } from "react";
import { Link, useLocation, useParams } from "react-router-dom";
import { Button, Header, Icon, Loader, Message, Table } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { PersonVersion, personName } from "../../app/models/person";
import CorrectPersonHistory from "./CorrectPersonHistory";

export default function PersonLifeline() {
    const { id } = useParams<{ id: string }>();
    const { search } = useLocation();
    const knownAt = new URLSearchParams(search).get("knownAt") ?? undefined;
    const [result, setResult] = useState<{ id: string; knownAt?: string; versions: PersonVersion[] | null }>();

    const [correction, setCorrection] = useState<PersonVersion>();
    const [reload, setReload] = useState(0);
    const [saved, setSaved] = useState("");
    const [adding, setAdding] = useState(false);

    useEffect(() => {
        let active = true;
        const request = knownAt ? agent.People.versions(id, knownAt) : agent.People.versions(id);
        request.then(versions => {
            if (active) setResult({ id, knownAt, versions });
        }).catch(() => {
            if (active) setResult({ id, knownAt, versions: null });
        });
        return () => { active = false; };
    }, [id, knownAt, reload]);

    const selected = result?.id === id && result.knownAt === knownAt ? result : undefined;
    const versions = selected?.versions;
    const personPath = `/people/${id}`;

    function refresh() {
        setCorrection(undefined);
        setAdding(false);
        setResult(undefined);
        setReload(previous => previous + 1);
    }

    return (
        <>
            <Header as="h1">Person lifeline</Header>
            <Link to={{ pathname: personPath, search }}>Back to person</Link>
            {knownAt && <Message info content={`Historical snapshot. Known at ${new Date(knownAt).toLocaleString()}. Read-only.`} />}
            {saved && (
                <Message positive style={{ paddingRight: "3.5em" }}>
                    <p role="status">{saved}</p>
                    <button className="ui basic icon button" type="button" aria-label="Dismiss success message"
                        style={{ position: "absolute", top: "0.5em", right: "0.5em", margin: 0 }}
                        onClick={() => setSaved("")}>
                        <Icon name="close" />
                    </button>
                </Message>
            )}
            {!knownAt && versions && versions.length > 0 && !adding && !correction && (
                <Button type="button" style={{ marginLeft: "0.5em" }}
                    onClick={() => { setSaved(""); setAdding(true); }}>Add version</Button>
            )}
            {!knownAt && (adding || correction?.id === id) && versions && (
                <CorrectPersonHistory key={correction?.archiveId ?? "add"} id={id} source={correction} versions={versions}
                    onCancel={() => { setCorrection(undefined); setAdding(false); }} onReload={refresh}
                    onSaved={() => { setSaved(adding ? "Version added." : "History corrected."); refresh(); }} />
            )}
            {!selected && <Loader active inline="centered" role="status" content="Loading lifeline..." />}
            {selected && !versions && <Message negative content="Unable to load this lifeline." />}
            {versions?.length === 0 && <Message info content="No profile versions recorded." />}
            {versions && versions.length > 0 && (
                <div style={{ overflowX: "auto", marginTop: "1em" }}>
                    <Table unstackable>
                        <caption>Recorded profiles in valid-time order. Finite end dates are exclusive.</caption>
                        <Table.Header>
                            <Table.Row>
                                {["Valid from", "Valid to", "Name", "Address", "Profile"].map(label =>
                                    <Table.HeaderCell key={label} scope="col">{label}</Table.HeaderCell>)}
                            </Table.Row>
                        </Table.Header>
                        <Table.Body>
                            {versions.map(version => {
                                const profileParams = new URLSearchParams(search);
                                profileParams.set("profileOn", version.validFrom);
                                const locality = [version.postalCode, version.city].filter(Boolean).join(" ");
                                const address = [version.streetAddress, locality, version.country].filter(Boolean).join(", ");
                                return (
                                    <Table.Row key={version.archiveId}>
                                        <Table.Cell>{version.validFrom}</Table.Cell>
                                        <Table.Cell>{version.validTo === "9999-12-31" ? "Open-ended" : version.validTo}</Table.Cell>
                                        <Table.Cell>{personName(version)}</Table.Cell>
                                        <Table.Cell>{address || "Unknown"}</Table.Cell>
                                        <Table.Cell>
                                            <Link to={{ pathname: personPath, search: profileParams.toString() }}
                                                aria-label={`View profile starting ${version.validFrom}`}>
                                                View profile
                                            </Link>
                                            {!knownAt && !correction && !adding && (
                                                <Button size="small" type="button" style={{ marginLeft: "0.5em" }}
                                                    aria-label={`Correct history starting ${version.validFrom}`}
                                                    onClick={() => { setSaved(""); setCorrection(version); }}>
                                                    Correct history
                                                </Button>
                                            )}
                                        </Table.Cell>
                                    </Table.Row>
                                );
                            })}
                        </Table.Body>
                    </Table>
                </div>
            )}
        </>
    );
}
