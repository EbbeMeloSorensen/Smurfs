import React, { useEffect, useState } from "react";
import axios from "axios";
import InfiniteScroll from "react-infinite-scroller";
import { Link } from "react-router-dom";
import { Button, Form, Header, Loader, Message, Segment } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { Pagination } from "../../app/models/pagination";
import { Term, TermRelation } from "../../app/models/term";

export default function TermRelations({ term, search, knownAt }: { term: Term; search: string; knownAt?: string }) {
    const [relations, setRelations] = useState<TermRelation[]>();
    const [failed, setFailed] = useState(false);
    const [pagination, setPagination] = useState<Pagination>();
    const [loading, setLoading] = useState(true);
    const [request, setRequest] = useState(() => ({ page: 1, knownAt: knownAt ?? new Date().toISOString() }));
    const [deletingId, setDeletingId] = useState<string>();
    const [deleteFailed, setDeleteFailed] = useState(false);
    const [draft, setDraft] = useState<TermRelation | "new">();

    useEffect(() => {
        let active = true;
        agent.Terms.relations(term.id, request.knownAt, request.page).then(result => {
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
    }, [term.id, request]);

    function reload() {
        setDraft(undefined);
        setDeleteFailed(false);
        setRelations(undefined);
        setFailed(false);
        setPagination(undefined);
        setLoading(true);
        setRequest({ page: 1, knownAt: new Date().toISOString() });
    }

    async function deleteRelation(relation: TermRelation) {
        if (deletingId || !window.confirm("Delete this relation?")) return;

        setDeletingId(relation.id);
        setDeleteFailed(false);
        try {
            await agent.Terms.deleteRelation(relation.id);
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
            {draft && <RelationForm term={term} relation={draft === "new" ? undefined : draft}
                onCancel={() => setDraft(undefined)} onReload={reload} onSaved={reload} />}
            <InfiniteScroll pageStart={0} initialLoad={false} loadMore={loadMore}
                hasMore={!loading && !failed && !draft && !deletingId && !!pagination && pagination.currentPage < pagination.totalPages}>
                {relations?.map(relation => {
                    const subject = relation.subjectTermId === term.id;
                    const other = subject ? relation.objectTermId : relation.subjectTermId;
                    const otherName = (subject ? relation.objectName : relation.subjectName) || "Unnamed term";
                    const link = <Link to={{ pathname: `/glossary/${other}`, search }}>{otherName}</Link>;
                    return (
                        <div key={relation.id} style={{ display: "flex", justifyContent: "space-between",
                            alignItems: "center", gap: "0.75em", padding: "0.5em 0", borderTop: "1px solid rgba(34, 36, 38, .12)" }}>
                            <div style={{ minWidth: 0, overflowWrap: "anywhere" }}>
                                <span>{subject ? term.name : link} {relation.description} {subject ? link : term.name}</span>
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
            {relations?.length === 0 && <p>No relations found.</p>}
        </Segment>
    );
}

function RelationForm({ term, relation, onCancel, onReload, onSaved }: {
    term: Term;
    relation?: TermRelation;
    onCancel: () => void;
    onReload: () => void;
    onSaved: () => void;
}) {
    const [name, setName] = useState("");
    const [matches, setMatches] = useState<Term[]>();
    const [searching, setSearching] = useState(false);
    const [other, setOther] = useState("");
    const [reverse, setReverse] = useState(false);
    const [description, setDescription] = useState(relation?.description ?? "");
    const [saving, setSaving] = useState(false);
    const [stale, setStale] = useState(false);
    const [error, setError] = useState("");
    const valid = !!description.trim() && (relation || other);
    const [nextPage, setNextPage] = useState<number>();

    async function findTerms(pageNumber = 1) {
        if (!name.trim() || searching || saving) return;
        setSearching(true);
        setError("");
        if (pageNumber === 1) {
            setOther("");
            setMatches(undefined);
            setNextPage(undefined);
        }
        try {
            const page = await agent.Terms.list(new URLSearchParams({
                name: name.trim(), pageNumber: String(pageNumber), pageSize: "25"
            }));
            const candidates = page.data.filter(candidate => candidate.id !== term.id);
            setMatches(previous => pageNumber === 1 ? candidates : [...(previous ?? []), ...candidates]);
            setNextPage(pageNumber < page.pagination.totalPages ? pageNumber + 1 : undefined);
        } catch {
            setError("Unable to search for terms.");
        } finally {
            setSearching(false);
        }
    }

    async function save() {
        if (!valid || saving || searching || stale) return;
        setSaving(true);
        setError("");
        const values = { description: description.trim() };
        try {
            if (relation) {
                await agent.Terms.reviseRelation(relation.id, { ...values, expectedArchiveId: relation.archiveId });
            } else {
                await agent.Terms.createRelation({
                    ...values, subjectTermId: reverse ? other : term.id, objectTermId: reverse ? term.id : other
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
                    <Form.Input id="relation-search" label="Find the other term by name" value={name}
                        disabled={saving || searching} onChange={(_, data) => {
                            setName(data.value);
                            setMatches(undefined);
                            setNextPage(undefined);
                            setOther("");
                        }} />
                    <Button type="button" disabled={saving || !name.trim()} loading={searching} onClick={() => findTerms()}>Find terms</Button>
                    {nextPage && <Button type="button" disabled={saving || searching}
                        onClick={() => findTerms(nextPage)}>Load more terms</Button>}
                    {!nextPage && matches?.length === 0 && <p>No other terms found.</p>}
                    {!!matches?.length && <Form.Field>
                        <label htmlFor="relation-other">Other term</label>
                        <select id="relation-other" value={other} disabled={saving} onChange={event => setOther(event.target.value)}>
                            <option value="">Select a term</option>
                            {matches.map(candidate => <option key={candidate.id} value={candidate.id}>{candidate.name}</option>)}
                        </select>
                    </Form.Field>}
                    <Form.Field>
                        <label htmlFor="relation-direction">Which term does the description start with?</label>
                        <select id="relation-direction" value={reverse ? "other" : "this"} disabled={saving}
                            onChange={event => setReverse(event.target.value === "other")}>
                            <option value="this">{term.name}</option>
                            <option value="other">The other term</option>
                        </select>
                    </Form.Field>
                </>
            )}
            <Form.Input id="relation-description" label="Description" placeholder="contains" required
                disabled={saving} value={description} onChange={(_, data) => setDescription(data.value)} />
            <div className="person-actions">
                <Button primary type="submit" disabled={!valid || saving || searching || stale} loading={saving}>Save relation</Button>
                <Button type="button" disabled={saving} onClick={onCancel}>Cancel</Button>
                {stale && <Button type="button" onClick={onReload}>Reload relations</Button>}
            </div>
        </Form>
    );
}
