import React, { useRef, useState } from "react";
import axios from "axios";
import { Link, useHistory, useLocation } from "react-router-dom";
import { Button, Form, Header, Message, Segment } from "semantic-ui-react";
import agent from "../../app/api/agent";
import PersonProfileFields, { profileFrom } from "./PersonProfileFields";

export default function CreatePersonForm() {
    const history = useHistory();
    const { search } = useLocation();
    const [profile, setProfile] = useState(() => profileFrom());
    const [validFrom, setValidFrom] = useState("");
    const [validTo, setValidTo] = useState("");
    const [expanded, setExpanded] = useState(false);
    const [saving, setSaving] = useState(false);
    const inFlight = useRef(false);
    const [error, setError] = useState("");
    const today = new Date().toISOString().slice(0, 10);
    const start = validFrom || today;
    const invalidRange = !!validTo && validTo <= start;
    const { latestPossibleBirthDate: birth, earliestPossibleDeathDate: death } = profile;
    const invalidBirth = !!birth && (birth < start || (!!validTo && validTo !== "9999-12-31" && birth >= validTo));
    const invalidDeath = !!death && (death < start || (!!validTo && death > validTo));
    const invalidDates = invalidRange || invalidBirth || invalidDeath;

    async function save() {
        if (inFlight.current || invalidDates) return;
        inFlight.current = true;
        setSaving(true);
        setError("");
        try {
            await agent.People.create({
                ...profile,
                ...(validFrom ? { validFrom } : {}),
                ...(validTo ? { validTo } : {})
            });
        } catch (failure) {
            inFlight.current = false;
            setSaving(false);
            const reason = axios.isAxiosError(failure) && failure.response?.status === 400
                ? failure.response.data : null;
            const messages = Array.isArray(failure) ? failure.filter(item => typeof item === "string").join(" ") : "";
            setError(messages || (typeof reason === "string" && reason ? reason : "Unable to create the person."));
            return;
        }
        const hasFiniteEnd = !!validTo && validTo !== "9999-12-31";
        const returnSearch = hasFiniteEnd ? search : validFrom ? `?validOn=${validFrom}` : "";
        history.push({ pathname: "/people", search: returnSearch });
    }

    return (
        <Segment>
            <Header as="h1">Create person</Header>
            {error && <Message negative content={error} />}
            <Form className="person-profile-form" onSubmit={save}>
                <PersonProfileFields profile={profile} disabled={saving} brief={!expanded}
                    onChange={changes => setProfile(previous => ({ ...previous, ...changes }))} />
                {expanded ? <>
                    <Form.Input id="create-person-from" label="Valid from" type="date" min="0001-01-01"
                        max="9999-12-30" disabled={saving} value={validFrom}
                        onChange={(_, data) => setValidFrom(data.value)} />
                    <Form.Input id="create-person-to" label="Valid to (exclusive)" type="date" min="0001-01-01"
                        max="9999-12-30" disabled={saving} value={validTo}
                        onChange={(_, data) => setValidTo(data.value)} />
                    <p>Leave Valid from blank to start today in UTC. Leave Valid to blank for an open-ended profile.</p>
                </> : null}
                {invalidRange && <Message negative content="Valid to must be later than Valid from." />}
                {invalidBirth && <Message negative content="Latest possible birth date must be within the initial version's valid interval." />}
                {invalidDeath && <Message negative content="Earliest possible death date must be within the initial version's valid interval. It may equal Valid to." />}
                <div className="person-actions">
                    {!expanded && (
                        <Button type="button" disabled={saving} onClick={() => setExpanded(true)}>Show more details</Button>
                    )}
                    <Button primary type="submit" disabled={saving || invalidDates} loading={saving}>Create person</Button>
                    {saving ? <Button type="button" disabled>Cancel</Button> :
                        <Link className="ui button" to={{ pathname: "/people", search }}>Cancel</Link>}
                </div>
            </Form>
        </Segment>
    );
}
