import React, { useState } from "react";
import axios from "axios";
import { Button, Form, Header, Message, Segment, Table } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { PersonCorrection, PersonVersion, personName } from "../../app/models/person";

const openEnd = "9999-12-31";

const fields = [
    ["firstName", "First name"], ["surname", "Surname"], ["nickname", "Nickname"],
    ["category", "Category"], ["description", "Description"], ["streetAddress", "Street address"],
    ["postalCode", "Postal code"], ["city", "City"], ["country", "Country"],
    ["phoneNumber", "Phone number"], ["emailAddress", "Email address"],
    ["latestPossibleBirthDate", "Latest possible birth date"],
    ["earliestPossibleDeathDate", "Earliest possible death date"]
] as const;

function profileFrom(version?: PersonVersion) {
    return {
        ...Object.fromEntries(fields.map(([key]) => [key, version?.[key] ?? null])) as Pick<PersonVersion, typeof fields[number][0]>,
        gender: version?.gender ?? null
    };
}

export default function CorrectPersonHistory({ id, source, versions, onCancel, onReload, onSaved }: {
    id: string;
    source?: PersonVersion;
    versions: PersonVersion[];
    onCancel: () => void;
    onReload: () => void;
    onSaved: () => void;
}) {
    const [draft, setDraft] = useState<PersonCorrection>(() => ({
        ...profileFrom(source),
        latestPossibleBirthDate: source ? source.latestPossibleBirthDate : versions[0]?.latestPossibleBirthDate ?? null,
        earliestPossibleDeathDate: source ? source.earliestPossibleDeathDate : versions[0]?.earliestPossibleDeathDate ?? null,
        validFrom: source?.validFrom ?? "",
        validTo: source?.validTo ?? openEnd,
        sourceArchiveId: source?.archiveId,
        expectedArchiveIds: versions.map(version => version.archiveId)
    }));
    const [templateId, setTemplateId] = useState("");
    const [saving, setSaving] = useState(false);
    const [stale, setStale] = useState(false);
    const [error, setError] = useState("");
    const validDates = !!draft.validFrom && !!draft.validTo && draft.validFrom < draft.validTo;
    const intervals = validDates ? previewTimeline(versions, draft) : [];
    const gaps: string[] = [];
    let end = intervals[0]?.to;
    for (const interval of intervals.slice(1)) {
        if (interval.from > end) {
            gaps.push(`${end} to ${interval.from}`);
        }
        if (interval.to > end) end = interval.to;
    }
    const changed = !source || draft.validFrom !== source.validFrom || draft.validTo !== source.validTo ||
        draft.gender !== source.gender || fields.some(([key]) => draft[key] !== source[key]);
    const duplicateNeighbor = !source && intervals.some(interval => interval.profile &&
        (interval.to === draft.validFrom || interval.from === draft.validTo) && sameProfile(interval.profile, draft));
    const canSave = validDates && !duplicateNeighbor && !gaps.length && changed && !saving && !stale;

    async function save() {
        if (!canSave) return;
        setSaving(true);
        setError("");
        try {
            await agent.People.correctHistory(id, draft);
        } catch (failure) {
            setSaving(false);
            if (axios.isAxiosError(failure) && failure.response?.status === 409) {
                setStale(true);
                setError("The lifeline changed. Reload it before saving.");
            } else if (Array.isArray(failure)) {
                setError(failure.filter(item => typeof item === "string").join(" ") || "Unable to save the correction.");
            } else {
                const reason = axios.isAxiosError(failure) && failure.response?.status === 400
                    ? failure.response.data : null;
                setError(typeof reason === "string" && reason ? reason : "Unable to save the correction.");
            }
            return;
        }
        onSaved();
    }

    return (
        <Segment>
            <Header as="h2">{source ? "Correct history" : "Add version"}</Header>
            {error && <Message negative content={error} />}
            <Form onSubmit={save}>
                {!source && versions.length > 0 && (
                    <Form.Field>
                        <label htmlFor="person-version-template">Copy details from</label>
                        <select id="person-version-template" value={templateId} disabled={saving}
                            onChange={event => {
                                const selected = event.target.value;
                                const template = versions.find(version => version.archiveId === selected);
                                setTemplateId(selected);
                                if (template) setDraft({ ...draft, ...profileFrom(template) });
                            }}>
                            <option value="">Select a version</option>
                            {versions.map(version => (
                                <option key={version.archiveId} value={version.archiveId}>
                                    {version.validFrom} to {version.validTo === openEnd ? "open-ended" : version.validTo}
                                    {" · "}{[version.streetAddress, version.city].filter(Boolean).join(", ") || "Address unknown"}
                                </option>
                            ))}
                        </select>
                    </Form.Field>
                )}
                <Form.Input id="validFrom" label="Valid from" type="date" required min="0001-01-01"
                    max="9999-12-30" disabled={saving} value={draft.validFrom}
                    onChange={(_, data) => setDraft({ ...draft, validFrom: data.value })} />
                <Form.Input id="validTo" label="Valid to (exclusive)" type="date" min="0001-01-01"
                    max="9999-12-30" disabled={saving} value={draft.validTo === openEnd ? "" : draft.validTo}
                    aria-describedby="correction-end-date-help"
                    onChange={(_, data) => setDraft({ ...draft, validTo: data.value || openEnd })} />
                <p id="correction-end-date-help">Leave Valid to blank for an open-ended profile.</p>
                {fields.map(([key, label]) => {
                    const isDate = key === "latestPossibleBirthDate" || key === "earliestPossibleDeathDate";
                    const props = { id: key, label, disabled: saving, value: draft[key] ?? "",
                        onChange: (_: React.SyntheticEvent, data: { value?: string | number }) =>
                            setDraft({ ...draft, [key]: data.value || null }) };
                    return key === "description" ? <Form.TextArea key={key} {...props} /> :
                        <Form.Input key={key} {...props} type={isDate ? "date" : "text"}
                            min={isDate ? "0001-01-01" : undefined} max={isDate ? "9999-12-31" : undefined} />;
                })}
                <Form.Field>
                    <label htmlFor="correction-gender">Gender</label>
                    <select id="correction-gender" value={draft.gender ?? ""} disabled={saving}
                        onChange={event => setDraft({ ...draft, gender: (event.target.value || null) as PersonVersion["gender"] })}>
                        <option value="">Unknown</option>
                        <option value="Male">Male</option>
                        <option value="Female">Female</option>
                        <option value="Other">Other</option>
                    </select>
                </Form.Field>
                <p>Birth and death bounds apply to every version in the lifeline.</p>
                <Header as="h3">Resulting lifeline</Header>
                {!validDates && <Message warning content="Valid from must be earlier than Valid to." />}
                {gaps.length > 0 && <Message negative content={`The correction leaves a gap: ${gaps.join("; ")}.`} />}
                {duplicateNeighbor && <Message negative content="The new version would be adjacent to an identical profile." />}
                {intervals.length > 0 && (
                    <div style={{ overflowX: "auto" }}>
                        <Table unstackable>
                            <Table.Header><Table.Row>
                                <Table.HeaderCell>Valid from</Table.HeaderCell>
                                <Table.HeaderCell>Valid to</Table.HeaderCell>
                                <Table.HeaderCell>Name</Table.HeaderCell>
                                <Table.HeaderCell>Profile</Table.HeaderCell>
                            </Table.Row></Table.Header>
                            <Table.Body>
                                {intervals.map(interval => (
                                    <Table.Row key={interval.key}>
                                        <Table.Cell>{interval.from}</Table.Cell>
                                        <Table.Cell>{interval.to === openEnd ? "Open-ended" : interval.to}</Table.Cell>
                                        <Table.Cell>{interval.name}</Table.Cell>
                                        <Table.Cell>{interval.change}</Table.Cell>
                                    </Table.Row>
                                ))}
                            </Table.Body>
                        </Table>
                    </div>
                )}
                {!changed && <p>No changes to save.</p>}
                <Button primary type="submit" disabled={!canSave} loading={saving}>{source ? "Save correction" : "Save version"}</Button>
                <Button type="button" disabled={saving} onClick={onCancel}>Cancel</Button>
                {stale && <Button type="button" onClick={onReload}>Reload lifeline and discard draft</Button>}
            </Form>
        </Segment>
    );
}

function sameProfile(version: PersonVersion, draft: PersonCorrection) {
    // Lifespan bounds apply to all rows in the resulting timeline.
    return version.gender === draft.gender && fields.every(([key]) =>
        key === "latestPossibleBirthDate" || key === "earliestPossibleDeathDate" || version[key] === draft[key]);
}

function previewTimeline(versions: PersonVersion[], draft: PersonCorrection) {
    const { validFrom, validTo, sourceArchiveId } = draft;
    const intervals: { key: string; from: string; to: string; name: string; change: string; profile?: PersonVersion }[] = [{ key: "correction", from: validFrom, to: validTo,
        name: [draft.firstName, draft.surname].filter(Boolean).join(" ") || "Unnamed person", change: sourceArchiveId ? "Corrected" : "Added" }];
    for (const version of versions) {
        if (version.archiveId === sourceArchiveId) continue;

        const overlaps = version.validFrom < validTo && validFrom < version.validTo;
        const row = { key: version.archiveId, from: version.validFrom, to: version.validTo,
            name: personName(version), change: "Unchanged interval", profile: version };
        if (!overlaps) {
            intervals.push(row);
        } else {
            const keepsStart = version.validFrom < validFrom;
            const keepsEnd = validTo < version.validTo;
            const change = keepsStart && keepsEnd ? "Split" : "Shortened";
            if (keepsStart) intervals.push({ ...row, key: row.key + "-start", to: validFrom, change });
            if (keepsEnd) intervals.push({ ...row, key: row.key + "-end", from: validTo, change });
        }
    }
    return intervals.sort((left, right) => left.from.localeCompare(right.from));
}
