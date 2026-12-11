import React, { useEffect, useState } from "react";
import { Link, useLocation, useParams } from "react-router-dom";
import { Button, Form, Header, Loader, Message, Segment, Table } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { Person, personName } from "../../app/models/person";
import RecordPersonChange from "./RecordPersonChange";

export default function PersonDetails() {
    const { id } = useParams<{ id: string }>();
    const { search } = useLocation();
    const [validOn, setValidOn] = useState(() =>
        new URLSearchParams(search).get("validOn") || new Date().toISOString().slice(0, 10));
    const [result, setResult] = useState<{ id: string; validOn: string; person: Person | null; failed?: boolean }>();

    const [editing, setEditing] = useState(false);
    const [reload, setReload] = useState(0);

    useEffect(() => {
        if (!validOn) return;

        let active = true;
        agent.People.details(id, validOn).then(person => {
            if (active) setResult({ id, validOn, person });
        }).catch(() => {
            if (active) setResult({ id, validOn, person: null, failed: true });
        });
        return () => { active = false; };
    }, [id, validOn, reload]);

    function showSavedProfile(date: string) {
        setEditing(false);
        setResult(undefined);
        if (date === validOn) {
            setReload(previous => previous + 1);
        } else {
            setValidOn(date);
        }
    }

    const selected = result?.id === id && result.validOn === validOn ? result : undefined;
    const person = selected?.person;
    const fields = person ? [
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
    ] : [];

    return (
        <>
            <Segment.Group>
                <Segment>
                    <Header as="h1">{person ? personName(person) : "Person details"}</Header>
                    <Link to={{ pathname: "/people", search }}>Back to People</Link>
                    {person && !editing && (
                        <Button floated="right" type="button" onClick={() => setEditing(true)}>Record a change</Button>
                    )}
                </Segment>
                <Segment>
                    <Form as="div">
                        <Form.Field>
                            <label htmlFor="person-valid-on">Valid on</label>
                            <input id="person-valid-on" type="date" min="0001-01-01" max="9999-12-31"
                                value={validOn} onChange={event => {
                                    setValidOn(event.target.value);
                                    setResult(undefined);
                                }} />
                        </Form.Field>
                    </Form>
                </Segment>
            </Segment.Group>
            {editing && <RecordPersonChange key={id} id={id} onCancel={() => setEditing(false)}
                onSaved={showSavedProfile} />}
            {!validOn && <Message info content="Choose a date to view the person's profile." />}
            {validOn && !selected && <Loader active inline="centered" role="status" content="Loading person..." />}
            {selected?.failed && <Message negative content="Unable to load this person." />}
            {selected && !selected.failed && !person && <Message info content="No profile for this date." />}
            {person && (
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
            )}
        </>
    );
}
