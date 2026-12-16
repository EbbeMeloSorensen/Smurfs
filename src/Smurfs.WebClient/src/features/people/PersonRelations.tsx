import React, { useEffect, useState } from "react";
import axios from "axios";
import InfiniteScroll from "react-infinite-scroller";
import { Link } from "react-router-dom";
import { Button, Form, Header, Loader, Message, Segment } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { Pagination } from "../../app/models/pagination";
import { Person, PersonRelation, PersonSummary, personName } from "../../app/models/person";

const openEnd = "9999-12-31";

export default function PersonRelations({ person, validOn, search, knownAt }: { person: Person; validOn: string; search: string; knownAt?: string }) {
    const [relations, setRelations] = useState<PersonRelation[]>();
    const [failed, setFailed] = useState(false);
    const [pagination, setPagination] = useState<Pagination>();
    const [loading, setLoading] = useState(true);
    const [request, setRequest] = useState(() => ({ page: 1, knownAt: knownAt ?? new Date().toISOString() }));
    const [deletingId, setDeletingId] = useState<string>();
    const [deleteFailed, setDeleteFailed] = useState(false);
    const [draft, setDraft] = useState<PersonRelation | "new">();

    useEffect(() => {
        let active = true;
        agent.People.relations(person.id, validOn, request.knownAt, request.page).then(result => {
            if (!active) return;
            setRelations(previous => request.page === 1 ? result.data : [...(previous ?? []), ...result.data]);
            setPagination(result.pagination);
            setLoading(false);
        }).catch(() => {
            if (!active) return;
            setFailed(true);
            setLoading(false);
        });
        return () => { active = false; };
    }, [person.id, validOn, request]);

    function reload() {
        setDraft(undefined);
        setRelations(undefined);
        setFailed(false);
        setPagination(undefined);
        setLoading(true);
        setRequest({ page: 1, knownAt: new Date().toISOString() });
    }

    async function deleteRelation(relation: PersonRelation) {
        if (deletingId || !window.confirm("Delete this relation?")) return;

        setDeletingId(relation.id);
        setDeleteFailed(false);
        try {
            await agent.People.deleteRelation(relation.id);
        } catch {
            setDeleteFailed(true);
            return;
        } finally {
            setDeletingId(undefined);
        }
        reload();
    }

    function loadMore() {
        if (loading || failed || !pagination || pagination.currentPage >= pagination.totalPages) return;
        setLoading(true);
        setRequest(previous => previous === request ? { ...previous, page: pagination.currentPage + 1 } : previous);
    }

    function retry() {
        setFailed(false);
        setLoading(true);
        setRequest(previous => ({ ...previous }));
    }

    return (
        <Segment>
            <div style={{ display: "flex", flexWrap: "wrap", alignItems: "center",
                justifyContent: "space-between", gap: "0.5em", marginBottom: "0.75em" }}>
                <Header as="h2" style={{ margin: 0 }}>Relations</Header>
                {!knownAt && !draft && <Button type="button" disabled={!!deletingId} onClick={() => setDraft("new")}>Add relation</Button>}
            </div>
            {deleteFailed && <Message negative content="Unable to delete this relation. Please try again." />}
            {draft && <RelationForm person={person} validOn={validOn} relation={draft === "new" ? undefined : draft}
                onCancel={() => setDraft(undefined)} onReload={reload} onSaved={reload} />}
            <InfiniteScroll pageStart={0} initialLoad={false} loadMore={loadMore}
                hasMore={!loading && !failed && !draft && !deletingId && !!pagination && pagination.currentPage < pagination.totalPages}>
                {relations?.map(relation => {
                    const subject = relation.subjectPersonId === person.id;
                    const other = subject ? relation.objectPersonId : relation.subjectPersonId;
                    const otherName = (subject ? relation.objectName : relation.subjectName) || "Unnamed person";
                    const params = new URLSearchParams(search);
                    params.set("profileOn", validOn);
                    const link = <Link to={{ pathname: `/people/${other}`, search: params.toString() }}>{otherName}</Link>;
                    const ended = !!relation.validTo && relation.validTo !== openEnd && relation.validTo <= validOn;
                    const dates = [
                        ended && "Ended",
                        relation.validFrom && `From ${relation.validFrom}`,
                        relation.validTo === openEnd ? "Open-ended" : relation.validTo && `Valid to ${relation.validTo}`
                    ].filter(Boolean).join(" · ");
                    return (
                        <div key={relation.id} style={{ display: "flex", justifyContent: "space-between",
                            alignItems: "center", gap: "0.75em", padding: "0.5em 0", borderTop: "1px solid rgba(34, 36, 38, .12)" }}>
                            <div style={{ minWidth: 0, overflowWrap: "anywhere" }}>
                                <span>{subject ? personName(person) : link} {relation.description} {subject ? link : personName(person)}</span>
                                {dates && <div><small>{dates}</small></div>}
                            </div>
                            {!knownAt && !draft && (
                                <div className="person-actions" style={{ flexShrink: 0 }}>
                                    <Button size="small" type="button" disabled={!!deletingId}
                                        onClick={() => setDraft(relation)}>Edit</Button>
                                    <Button size="small" type="button" negative disabled={!!deletingId}
                                        loading={deletingId === relation.id} onClick={() => deleteRelation(relation)}>
                                        Delete
                                    </Button>
                                </div>
                            )}
                        </div>
                    );
                })}
            </InfiniteScroll>
            {loading && <Loader active inline="centered" role="status" content="Loading relations..." />}
            {failed && <Message negative>
                <p>Unable to load relations.</p>
                <Button type="button" onClick={retry}>Retry</Button>
            </Message>}
            {relations?.length === 0 && <p>No relations for this date.</p>}
        </Segment>
    );
}

function RelationForm({ person, validOn, relation, onCancel, onReload, onSaved }: {
    person: Person;
    validOn: string;
    relation?: PersonRelation;
    onCancel: () => void;
    onReload: () => void;
    onSaved: () => void;
}) {
    const [name, setName] = useState("");
    const [matches, setMatches] = useState<PersonSummary[]>();
    const [searching, setSearching] = useState(false);
    const [other, setOther] = useState("");
    const [reverse, setReverse] = useState(false);
    const [description, setDescription] = useState(relation?.description ?? "");
    const [from, setFrom] = useState(relation?.validFrom ?? "");
    const [endKind, setEndKind] = useState(relation?.validTo === openEnd ? "open" : relation?.validTo ? "date" : "unknown");
    const [to, setTo] = useState(relation?.validTo === openEnd ? "" : relation?.validTo ?? "");
    const [saving, setSaving] = useState(false);
    const [stale, setStale] = useState(false);
    const [error, setError] = useState("");
    const end = endKind === "open" ? openEnd : endKind === "date" ? to : null;
    const valid = !!description.trim() && (relation || other) &&
        (endKind !== "date" || (!!to && (!from || from < to)));

    async function findPeople() {
        if (!name.trim() || searching) return;
        setSearching(true);
        setError("");
        setOther("");
        try {
            const page = await agent.People.list(new URLSearchParams({
                fullName: name.trim(), validOn, pageNumber: "1", pageSize: "25"
            }));
            setMatches(page.data.filter(candidate => candidate.id !== person.id && candidate.archiveId));
        } catch {
            setError("Unable to search for people.");
        } finally {
            setSearching(false);
        }
    }

    async function save() {
        if (!valid || saving || stale) return;
        setSaving(true);
        setError("");
        const values = { description: description.trim(), validFrom: from || null, validTo: end };
        try {
            if (relation) {
                await agent.People.reviseRelation(relation.id, { ...values, expectedArchiveId: relation.archiveId });
            } else {
                await agent.People.createRelation({
                    ...values, subjectPersonId: reverse ? other : person.id, objectPersonId: reverse ? person.id : other
                });
            }
        } catch (failure) {
            setSaving(false);
            if (axios.isAxiosError(failure) && failure.response?.status === 409) {
                setStale(true);
                setError("This relation changed. Reload the relations before saving.");
            } else {
                const reason = axios.isAxiosError(failure) && failure.response?.status === 400
                    ? failure.response.data : null;
                setError(typeof reason === "string" && reason ? reason : "Unable to save the relation.");
            }
            return;
        }
        onSaved();
    }

    return (
        <Form className="person-profile-form" style={{ marginBottom: "1rem" }} onSubmit={save}>
            <Header as="h3">{relation ? "Edit relation" : "Add relation"}</Header>
            {error && <Message negative content={error} />}
            {!relation && (
                <>
                    <Form.Input id="relation-search" label="Find the other person by name" value={name}
                        disabled={saving} onChange={(_, data) => setName(data.value)} />
                    <Button type="button" disabled={saving || !name.trim()} loading={searching} onClick={findPeople}>Find people</Button>
                    {matches?.length === 0 && <p>No other people found for this date.</p>}
                    {!!matches?.length && <Form.Field>
                        <label htmlFor="relation-other">Other person</label>
                        <select id="relation-other" value={other} disabled={saving} onChange={event => setOther(event.target.value)}>
                            <option value="">Select a person</option>
                            {matches.map(candidate => <option key={candidate.id} value={candidate.id}>{personName(candidate)}</option>)}
                        </select>
                    </Form.Field>}
                    <Form.Field>
                        <label htmlFor="relation-direction">Who does the description start with?</label>
                        <select id="relation-direction" value={reverse ? "other" : "this"} disabled={saving}
                            onChange={event => setReverse(event.target.value === "other")}>
                            <option value="this">{personName(person)}</option>
                            <option value="other">The other person</option>
                        </select>
                    </Form.Field>
                </>
            )}
            <Form.Input id="relation-description" label="Description" placeholder="is married to" required
                disabled={saving} value={description} onChange={(_, data) => setDescription(data.value)} />
            <Form.Input id="relation-start" label="Valid from (blank if unknown)" type="date" min="0001-01-01"
                max="9999-12-30" value={from} disabled={saving} onChange={(_, data) => setFrom(data.value)} />
            <Form.Field>
                <label htmlFor="relation-end-kind">Valid to</label>
                <select id="relation-end-kind" value={endKind} disabled={saving}
                    onChange={event => setEndKind(event.target.value)}>
                    <option value="unknown">Unknown</option>
                    <option value="open">Open-ended</option>
                    <option value="date">Known date</option>
                </select>
            </Form.Field>
            {endKind === "date" && <Form.Input id="relation-end" label="End date (exclusive)" type="date"
                min="0001-01-01" max="9999-12-30" required disabled={saving} value={to}
                onChange={(_, data) => setTo(data.value)} />}
            <div className="person-actions">
                <Button primary type="submit" disabled={!valid || saving || stale} loading={saving}>Save relation</Button>
                <Button type="button" disabled={saving} onClick={onCancel}>Cancel</Button>
                {stale && <Button type="button" onClick={onReload}>Reload relations</Button>}
            </div>
        </Form>
    );
}
