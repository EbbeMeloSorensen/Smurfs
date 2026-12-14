import React, { useEffect, useState } from "react";
import axios from "axios";
import { Button, Form, Header, Loader, Message, Segment } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { PersonVersion, PersonVersionUpdate } from "../../app/models/person";

const textFields = [
    ["firstName", "First name"],
    ["surname", "Surname"],
    ["nickname", "Nickname"],
    ["category", "Category"],
    ["description", "Description"],
    ["streetAddress", "Street address"],
    ["postalCode", "Postal code"],
    ["city", "City"],
    ["country", "Country"],
    ["phoneNumber", "Phone number"],
    ["emailAddress", "Email address"]
] as const;

function offsetDate(date: string, days: number) {
    const value = new Date(date + "T00:00:00Z");
    value.setUTCDate(value.getUTCDate() + days);
    return value.toISOString().slice(0, 10);
}

function effectiveDateRange(version: PersonVersion, today: string) {
    const birth = version.latestPossibleBirthDate;
    const death = version.earliestPossibleDeathDate;
    const lowerBound = birth && birth > version.validFrom ? birth : version.validFrom;
    const min = lowerBound < today ? offsetDate(lowerBound, 1) : undefined;
    const lastValidDate = version.validTo <= today ? offsetDate(version.validTo, -1) : today;
    const max = death && death < lastValidDate ? death : lastValidDate;
    return { min, max };
}

function editableProfile(version: PersonVersion) {
    const { firstName, surname, nickname, gender, category, description, streetAddress, postalCode,
        city, country, phoneNumber, emailAddress } = version;
    return { firstName, surname, nickname, gender, category, description, streetAddress, postalCode,
        city, country, phoneNumber, emailAddress };
}

export default function RecordPersonChange({ id, onCancel, onSaved }: {
    id: string;
    onCancel: () => void;
    onSaved: (date: string) => void;
}) {
    const [loadAttempt, setLoadAttempt] = useState(0);
    const [source, setSource] = useState<PersonVersion>();
    const [draft, setDraft] = useState<PersonVersionUpdate>();
    const [error, setError] = useState("");
    const [saving, setSaving] = useState(false);
    const [conflict, setConflict] = useState(false);
    const today = new Date().toISOString().slice(0, 10);
    const { min, max } = source ? effectiveDateRange(source, today) : { min: undefined, max: today };
    const validDate = !!(draft && min && draft.validFrom >= min && draft.validFrom <= max);

    const profileChanged = !!source && !!draft && ((source.gender ?? null) !== (draft.gender ?? null) ||
        textFields.some(([key]) => (source[key] ?? null) !== (draft[key] ?? null)));

    useEffect(() => {
        let active = true;
        agent.People.versions(id).then(versions => {
            if (!active) return;

            // The API orders equal starts by descending archive ID.
            const latest = versions.reduce<PersonVersion | undefined>((current, version) =>
                !current || version.validFrom > current.validFrom ? version : current, undefined);
            if (!latest) {
                setError("This person has no recorded profile to update.");
                return;
            }

            const range = effectiveDateRange(latest, new Date().toISOString().slice(0, 10));
            setSource(latest);
            setDraft({
                ...editableProfile(latest),
                validFrom: range.min && range.min <= range.max ? range.max : "",
                expectedArchiveId: latest.archiveId
            });
        }).catch(() => {
            if (active) setError("Unable to load the latest profile.");
        });
        return () => { active = false; };
    }, [id, loadAttempt]);

    function reload() {
        setDraft(undefined);
        setSource(undefined);
        setError("");
        setConflict(false);
        setLoadAttempt(attempt => attempt + 1);
    }

    async function save() {
        if (!draft || !validDate || !profileChanged || saving || conflict) return;

        setSaving(true);
        setError("");
        try {
            await agent.People.recordChange(id, draft);
        } catch (failure) {
            setSaving(false);
            if (axios.isAxiosError(failure) && failure.response?.status === 409) {
                setConflict(true);
                setError("The latest profile changed while you were editing. Reload it before saving.");
            } else {
                const reason = axios.isAxiosError(failure) && failure.response?.status === 400
                    ? failure.response.data : null;
                setError(typeof reason === "string" && reason ? reason : "Unable to save the profile change.");
            }
            return;
        }
        onSaved(draft.validFrom);
    }

    return (
        <Segment>
            <Header as="h2">Record a change</Header>
            {error && <Message negative content={error} />}
            {!draft && !error && <Loader active inline="centered" role="status" content="Loading latest profile..." />}
            {draft && source && (
                <Form className="person-profile-form" onSubmit={save}>
                    <p>Based on the latest profile, valid from {source.validFrom}.</p>
                    {source.latestPossibleBirthDate && <p>Effective date must be after {source.latestPossibleBirthDate} (latest possible birth date).</p>}
                    {source.earliestPossibleDeathDate && <p>Effective date must be on or before {source.earliestPossibleDeathDate} (earliest possible death date).</p>}
                    {min && min <= max ? (
                        <Form.Field>
                            <label htmlFor="person-change-effective">Effective from</label>
                            <input id="person-change-effective" type="date" min={min} max={max} required
                                disabled={saving} value={draft.validFrom}
                                onChange={event => setDraft({ ...draft, validFrom: event.target.value })} />
                        </Form.Field>
                    ) : <Message info content="There is no eligible effective date for the latest profile." />}
                    {textFields.map(([key, label]) => {
                        const props = {
                            id: "person-change-" + key,
                            value: draft[key] ?? "",
                            disabled: saving,
                            onChange: (event: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) =>
                                setDraft({ ...draft, [key]: event.target.value || null })
                        };
                        return (
                            <Form.Field key={key}>
                                <label htmlFor={props.id}>{label}</label>
                                {key === "description" ? <textarea {...props} /> : <input {...props} />}
                            </Form.Field>
                        );
                    })}
                    <Form.Field>
                        <label htmlFor="person-change-gender">Gender</label>
                        <select id="person-change-gender" disabled={saving} value={draft.gender ?? ""}
                            onChange={event => setDraft({
                                ...draft, gender: (event.target.value || null) as PersonVersionUpdate["gender"]
                            })}>
                            <option value="">Unknown</option>
                            <option value="Male">Male</option>
                            <option value="Female">Female</option>
                            <option value="Other">Other</option>
                        </select>
                    </Form.Field>
                    {!profileChanged && <p>Change at least one profile field to save a new version.</p>}
                    <div className="person-actions">
                        <Button primary type="submit" loading={saving} disabled={!validDate || !profileChanged || saving || conflict}>
                            Save change
                        </Button>
                        <Button type="button" disabled={saving} onClick={onCancel}>Cancel</Button>
                    </div>
                </Form>
            )}
            {error && (!draft || conflict) && (
                <Button type="button" onClick={reload}>
                    {conflict ? "Reload latest profile and discard draft" : "Retry loading"}
                </Button>
            )}
            {!draft && <Button type="button" onClick={onCancel}>Cancel</Button>}
        </Segment>
    );
}
