import React, { useEffect, useState } from "react";
import { Link, useLocation, useParams } from "react-router-dom";
import { Header, Loader, Message, Table } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { PersonVersion, personName } from "../../app/models/person";

export default function PersonLifeline() {
    const { id } = useParams<{ id: string }>();
    const { search } = useLocation();
    const [result, setResult] = useState<{ id: string; versions: PersonVersion[] | null }>();

    useEffect(() => {
        let active = true;
        agent.People.versions(id).then(versions => {
            if (active) setResult({ id, versions });
        }).catch(() => {
            if (active) setResult({ id, versions: null });
        });
        return () => { active = false; };
    }, [id]);

    const selected = result?.id === id ? result : undefined;
    const versions = selected?.versions;
    const personPath = `/people/${id}`;

    return (
        <>
            <Header as="h1">Person lifeline</Header>
            <Link to={{ pathname: personPath, search }}>Back to person</Link>
            {!selected && <Loader active inline="centered" role="status" content="Loading lifeline..." />}
            {selected && !versions && <Message negative content="Unable to load this lifeline." />}
            {versions?.length === 0 && <Message info content="No profile versions recorded." />}
            {versions && versions.length > 0 && (
                <div style={{ overflowX: "auto", marginTop: "1em" }}>
                    <Table unstackable>
                        <caption>Recorded profiles in valid-time order. Finite end dates are exclusive.</caption>
                        <Table.Header>
                            <Table.Row>
                                {["Valid from", "Valid to", "Name", "Address", "Category", "Profile"].map(label =>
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
                                        <Table.Cell>{version.category || "Unknown"}</Table.Cell>
                                        <Table.Cell>
                                            <Link to={{ pathname: personPath, search: profileParams.toString() }}
                                                aria-label={`View profile starting ${version.validFrom}`}>
                                                View profile
                                            </Link>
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
