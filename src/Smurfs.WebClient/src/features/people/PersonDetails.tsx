import React, { useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { Header, Message, Segment, Table } from "semantic-ui-react";
import agent from "../../app/api/agent";
import LoadingComponent from "../../app/layout/LoadingComponents";
import { Person, personName } from "../../app/models/person";

export default function PersonDetails() {
    const { id } = useParams<{ id: string }>();
    const [result, setResult] = useState<{ id: string; person: Person | null }>();

    useEffect(() => {
        let active = true;
        agent.People.details(id).then(person => {
            if (active) setResult({ id, person });
        }).catch(() => {
            if (active) setResult({ id, person: null });
        });
        return () => { active = false; };
    }, [id]);

    if (result?.id !== id) return <LoadingComponent content="Loading person..." />;
    const person = result.person;
    if (!person) {
        return (
            <Message negative>
                <p>Unable to load this person.</p>
                <Link to="/people">Back to People</Link>
            </Message>
        );
    }

    const fields = [
        ["First name", person.firstName],
        ["Surname", person.surname],
        ["Nickname", person.nickname],
        ["Gender", person.gender],
        ["Category", person.category],
        ["Description", person.description],
        ["Street address", person.streetAddress],
        ["Postal code", person.postalCode],
        ["City", person.city],
        ["Country", person.country],
        ["Phone number", person.phoneNumber],
        ["Email address", person.emailAddress],
        ["Latest possible birth date", person.latestPossibleBirthDate],
        ["Earliest possible death date", person.earliestPossibleDeathDate],
        ["Valid from", person.validFrom],
        ["Valid to", person.validTo === "9999-12-31" ? "Open-ended" : person.validTo]
    ];

    return (
        <>
            <Segment.Group>
                <Segment>
                    <Header as="h1">{personName(person)}</Header>
                    <Link to="/people">Back to People</Link>
                </Segment>
            </Segment.Group>
            <Table definition>
                <Table.Body>
                    {fields.map(([label, value]) => (
                        <Table.Row key={label}>
                            <Table.Cell as="th" scope="row">{label}</Table.Cell>
                            <Table.Cell style={{ whiteSpace: "pre-wrap", overflowWrap: "anywhere" }}>
                                {value?.trim() ? value : "Unknown"}
                            </Table.Cell>
                        </Table.Row>
                    ))}
                </Table.Body>
            </Table>
        </>
    );
}
