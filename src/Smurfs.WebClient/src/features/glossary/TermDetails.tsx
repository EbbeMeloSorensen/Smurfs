import React, { useEffect, useState } from "react";
import { Link, Redirect, useHistory, useLocation, useParams } from "react-router-dom";
import { Button, Form, Header, Loader, Message, Segment } from "semantic-ui-react";
import agent from "../../app/api/agent";
import TermRelations from "./TermRelations";
import { Term } from "../../app/models/term";

export default function TermDetails() {
    const { id } = useParams<{ id?: string }>();
    const { search } = useLocation();
    const knownAt = new URLSearchParams(search).get("knownAt") || undefined;
    if (!id && knownAt) return <Redirect to={{ pathname: "/glossary", search }} />;
    return <TermPage key={id + search} id={id} search={search} knownAt={knownAt} />;
}

function TermPage({ id, search, knownAt }: { id?: string; search: string; knownAt?: string }) {
    const history = useHistory();
    const list = { pathname: "/glossary", search };
    const [term, setTerm] = useState<Term>();
    const [editing, setEditing] = useState(!id);
    const [name, setName] = useState("");
    const [description, setDescription] = useState("");
    const [category, setCategory] = useState("");
    const [source, setSource] = useState("");
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState("");
    const [conflict, setConflict] = useState(false);
    const [attempt, setAttempt] = useState(0);

    useEffect(() => {
        if (!id) return;
        let active = true;
        agent.Terms.details(id, knownAt).then(result => {
            if (active) setTerm(result);
        }).catch(() => {
            if (active) setError("Unable to load this term.");
        });
        return () => { active = false; };
    }, [id, knownAt, attempt]);

    function reload() {
        setError("");
        setTerm(undefined);
        setConflict(false);
        setEditing(false);
        setAttempt(previous => previous + 1);
    }

    const content = {
        name: name.trim(),
        description: description || null,
        category: category || null,
        source: source || null
    };
    const unchanged = term && content.name === term.name && description === (term.description ?? "")
        && category === (term.category ?? "") && source === (term.source ?? "");

    async function save() {
        if (busy || knownAt || !content.name || unchanged || conflict) return;
        setBusy(true);
        setError("");
        try {
            if (term) {
                await agent.Terms.update(term.id, { ...content, expectedArchiveId: term.archiveId });
                reload();
            } else {
                const created = await agent.Terms.create(content);
                history.replace({ pathname: "/glossary/" + created.id, search });
            }
        } catch (reason: any) {
            if (reason?.response?.status === 409) {
                setConflict(true);
                setError("This term has changed. Copy any edits you want to keep before reloading.");
            } else {
                setError("Unable to save this term. Please try again.");
            }
        } finally {
            setBusy(false);
        }
    }

    async function deleteTerm() {
        if (!term || knownAt || busy || !window.confirm(`Delete ${term.name} from the Glossary?`)) return;
        setBusy(true);
        setError("");
        try {
            await agent.Terms.delete(term.id);
            history.replace(list);
        } catch {
            setError("Unable to delete this term. Please try again.");
            setBusy(false);
        }
    }

    return (
        <Segment.Group style={{ overflowWrap: "anywhere" }}>
            <Segment>
                <Header as="h1">{editing ? (id ? "Edit term" : "Create term") : term?.name ?? "Term details"}</Header>
                <Link to={list}>Back to Glossary</Link>
                {knownAt && <Message info content={`Historical snapshot. Known at ${new Date(knownAt).toLocaleString()}. Read-only.`} />}
            </Segment>
            <Segment>
                {error && <Message negative>
                    <p>{error}</p>
                    {(conflict || (id && !term)) && <Button onClick={reload}>{conflict ? "Reload term" : "Retry"}</Button>}
                </Message>}
                {editing ? (
                    <Form onSubmit={save}>
                        <Form.Field required>
                            <label htmlFor="term-name">Name</label>
                            <input id="term-name" required value={name} disabled={busy}
                                onChange={event => setName(event.target.value)} />
                        </Form.Field>
                        <Form.Field>
                            <label htmlFor="term-category">Category</label>
                            <input id="term-category" value={category} disabled={busy}
                                onChange={event => setCategory(event.target.value)} />
                        </Form.Field>
                        <Form.Field>
                            <label htmlFor="term-description">Description</label>
                            <textarea id="term-description" rows={6} value={description} disabled={busy}
                                onChange={event => setDescription(event.target.value)} />
                        </Form.Field>
                        <Form.Field>
                            <label htmlFor="term-source">Source</label>
                            <textarea id="term-source" rows={2} value={source} disabled={busy}
                                onChange={event => setSource(event.target.value)} />
                        </Form.Field>
                        <Button primary type="submit" disabled={busy || !content.name || unchanged || conflict} loading={busy}>
                            {id ? "Save changes" : "Create term"}
                        </Button>
                        <Button type="button" disabled={busy} onClick={() => {
                            if (!id) history.replace(list);
                            else if (conflict) reload();
                            else { setEditing(false); setError(""); }
                        }}>Cancel</Button>
                    </Form>
                ) : term ? (
                    <>
                        {term.category && <>
                            <Header as="h3">Category</Header>
                            <p style={{ overflowWrap: "anywhere" }}>{term.category}</p>
                        </>}
                        <Header as="h3">Description</Header>
                        <p style={{ whiteSpace: "pre-wrap" }}>{term.description || "No description."}</p>
                        {term.source && <>
                            <Header as="h3">Source</Header>
                            <p style={{ whiteSpace: "pre-wrap", overflowWrap: "anywhere" }}>{term.source}</p>
                        </>}
                        {!knownAt && <div className="person-actions">
                            <Button primary disabled={busy} onClick={() => {
                                setError("");
                                setName(term.name);
                                setDescription(term.description ?? "");
                                setCategory(term.category ?? "");
                                setSource(term.source ?? "");
                                setEditing(true);
                            }}>Edit term</Button>
                            <Button negative disabled={busy} loading={busy} onClick={deleteTerm}>Delete term</Button>
                        </div>}
                    </>
                ) : !error && <Loader active inline="centered">Loading term</Loader>}
            </Segment>
            {term && !editing && <TermRelations term={term} search={search} knownAt={knownAt} />}
        </Segment.Group>
    );
}
