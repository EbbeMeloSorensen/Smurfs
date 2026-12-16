import React, { useEffect, useState } from "react";
import { Link, useHistory, useLocation, useParams } from "react-router-dom";
import { Button, Form, Header, Loader, Message, Segment, Table } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { Person, personName } from "../../app/models/person";
import RecordPersonChange from "./RecordPersonChange";
import PersonRelations from "./PersonRelations";

export default function PersonDetails() {
    const { id } = useParams<{ id: string }>();
    const { search } = useLocation();
    const knownAt = new URLSearchParams(search).get("knownAt") ?? undefined;
    const history = useHistory();
    const [validOn, setValidOn] = useState(() => {
        const params = new URLSearchParams(search);
        return (params.get("profileOn") ?? params.get("validOn")) || new Date().toISOString().slice(0, 10);
    });
    const [result, setResult] = useState<{ id: string; validOn: string; knownAt?: string; person: Person | null; lifelineStart?: string; lifelineEnd?: string; showingLastProfile?: boolean; failed?: boolean }>();

    const [editing, setEditing] = useState(false);
    const [deleting, setDeleting] = useState(false);
    const [deleteFailed, setDeleteFailed] = useState(false);
    const [reload, setReload] = useState(0);

    useEffect(() => {
        if (!validOn) return;

        let active = true;
        const request = knownAt ? agent.People.details(id, validOn, knownAt) : agent.People.details(id, validOn);
        request.then(async person => {
            if (!active) return;
            if (person) {
                setResult({ id, validOn, knownAt, person });
                if (!person.latestPossibleBirthDate && !person.earliestPossibleDeathDate) return;
            }

            try {
                const timeline = await agent.People.versions(id, knownAt, !person);
                if (!active) return;

                const first = timeline[0];
                const last = timeline[timeline.length - 1];
                const showingLastProfile = !person && !!last &&
                    timeline.every(version => version.validTo !== "9999-12-31" && version.validTo <= validOn);
                setResult({ id, validOn, knownAt, person: showingLastProfile ? last : person,
                    lifelineStart: first?.validFrom, lifelineEnd: last?.validTo, showingLastProfile });
            } catch {
                if (active && !person) setResult({ id, validOn, knownAt, person: null, failed: true });
            }
        }).catch(() => {
            if (active) setResult({ id, validOn, knownAt, person: null, failed: true });
        });
        return () => { active = false; };
    }, [id, validOn, knownAt, reload]);

    function showSavedProfile(date: string) {
        setEditing(false);
        setResult(undefined);
        if (date === validOn) {
            setReload(previous => previous + 1);
        } else {
            setValidOn(date);
        }
    }

    const selected = result?.id === id && result.validOn === validOn && result.knownAt === knownAt ? result : undefined;
    const person = selected?.person;
    const listParams = new URLSearchParams(search);
    listParams.delete("profileOn");
    const lifelineParams = new URLSearchParams(listParams);
    if (validOn) lifelineParams.set("profileOn", validOn);

    async function deletePerson() {
        if (knownAt || !person || deleting || !window.confirm(`Delete ${personName(person)} from People?`)) return;

        setDeleting(true);
        setDeleteFailed(false);
        try {
            await agent.People.delete(id);
        } catch {
            setDeleting(false);
            setDeleteFailed(true);
            return;
        }
        history.replace({ pathname: "/people", search: listParams.toString() });
    }

    const birthBound = person?.latestPossibleBirthDate;
    const dateOfBirth = birthBound && birthBound === selected?.lifelineStart ? birthBound : undefined;
    const lifelineEnd = selected?.lifelineEnd;
    const deathBound = person?.earliestPossibleDeathDate;
    const dateOfDeath = deathBound && deathBound === lifelineEnd && lifelineEnd !== "9999-12-31"
        ? deathBound : undefined;
    let age: string | undefined;
    if (!selected?.showingLastProfile && dateOfBirth && lifelineEnd && validOn >= dateOfBirth &&
        (lifelineEnd === "9999-12-31" || validOn < lifelineEnd)) {
        const yearDifference = Number(validOn.slice(0, 4)) - Number(dateOfBirth.slice(0, 4));
        const birthdayPassed = validOn.slice(5) >= dateOfBirth.slice(5);
        age = String(yearDifference - (birthdayPassed ? 0 : 1));
    }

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
        [dateOfBirth ? "Date of birth" : "Latest possible birth date", birthBound],
        ["Age", age],
        [dateOfDeath ? "Date of death" : "Earliest possible death date",
            dateOfDeath && validOn < dateOfDeath ? undefined : deathBound]
    ].filter(([, value]) => value?.trim()) : [];

    return (
        <>
            <Segment.Group>
                <Segment>
                    <Header as="h1">{person ? personName(person) : "Person details"}</Header>
                    <Link to={{ pathname: "/people", search: listParams.toString() }}>Back to People</Link>
                </Segment>
                <Segment>
                    {knownAt && <Message info content={`Historical snapshot. Known at ${new Date(knownAt).toLocaleString()}. Read-only.`} />}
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
                    {selected?.showingLastProfile && (
                        <Message info content="The person was already deceased on the selected date. Showing their last recorded profile." />
                    )}
                    {person?.validFrom && (
                        <p style={{ marginTop: "0.5em" }}>
                            Profile applies from {person.validFrom}
                            {person.validTo === "9999-12-31" ? " onward." :
                                person.validTo ? ` until ${person.validTo} (exclusive).` : ". End date unknown."}
                        </p>
                    )}
                    {!editing && (
                        <div className="person-actions" style={{ marginTop: "1em" }}>
                            {person && !knownAt && (
                                <Button type="button" disabled={deleting} onClick={() => setEditing(true)}>Record a change</Button>
                            )}
                            <Link className="ui button" to={{ pathname: `/people/${id}/lifeline`,
                                search: lifelineParams.toString() }}>View lifeline</Link>
                            {person && !knownAt && (
                                <Button type="button" negative loading={deleting} disabled={deleting}
                                    onClick={deletePerson}>Delete person</Button>
                            )}
                        </div>
                    )}
                </Segment>
            </Segment.Group>
            {deleteFailed && <Message negative content="Unable to delete this person. Please try again." />}
            {editing && !knownAt && <RecordPersonChange key={id} id={id} onCancel={() => setEditing(false)}
                onSaved={showSavedProfile} />}
            {!validOn && <Message info content="Choose a date to view the person's profile." />}
            {validOn && !selected && <Loader active inline="centered" role="status" content="Loading person..." />}
            {selected?.failed && <Message negative content="Unable to load this person." />}
            {selected && !selected.failed && !person && <Message info content="No profile for this date." />}
            {person && !editing && fields.length > 0 && (
                <Table compact unstackable>
                    <Table.Body>
                        {fields.map(([label, value]) => (
                            <Table.Row key={label}>
                                <Table.Cell as="th" scope="row" style={{ width: "clamp(8rem, 30vw, 15rem)", verticalAlign: "top" }}>
                                    {label}
                                </Table.Cell>
                                <Table.Cell style={{ whiteSpace: "pre-wrap", overflowWrap: "anywhere", verticalAlign: "top" }}>
                                    {value}
                                </Table.Cell>
                            </Table.Row>
                        ))}
                    </Table.Body>
                </Table>
            )}
            {person && !editing && <PersonRelations key={`${id}:${validOn}:${knownAt ?? ""}`} person={person} validOn={validOn} knownAt={knownAt}
                search={listParams.toString()} />}
        </>
    );
}
