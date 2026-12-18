import React, { useEffect, useState } from "react";
import InfiniteScroll from "react-infinite-scroller";
import { Link, useHistory, useLocation } from "react-router-dom";
import { Button, Form, Grid, Header, List, Loader, Message } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { Term } from "../../app/models/term";
import { Pagination, PagingParams } from "../../app/models/pagination";

type Sorting = "name" | "created";

function localDateTime(instant: string) {
    const date = new Date(instant);
    if (!Number.isFinite(date.getTime())) return "";
    return new Date(date.getTime() - date.getTimezoneOffset() * 60_000).toISOString().slice(0, 19);
}

export default function GlossaryDashboard() {
    const location = useLocation();
    return <GlossarySearch key={location.search} searchParams={location.search} />;
}

function GlossarySearch({ searchParams }: { searchParams: string }) {
    const history = useHistory();
    const [request, setRequest] = useState(() => {
        const params = new URLSearchParams(searchParams);
        const sorting: Sorting = params.get("sorting") === "created" ? "created" : "name";
        return {
            name: params.get("name") ?? "",
            sorting,
            knownAt: params.get("knownAt") ?? "",
            page: 1
        };
    });
    const [name, setName] = useState(request.name);
    const [historical, setHistorical] = useState(!!request.knownAt);
    const [knownAtLocal, setKnownAtLocal] = useState(() => localDateTime(request.knownAt || new Date().toISOString()));
    const knownAtDate = new Date(knownAtLocal);
    const validKnownAt = !historical || Number.isFinite(knownAtDate.getTime());
    const [sorting, setSorting] = useState(request.sorting);
    const [terms, setTerms] = useState<Term[]>([]);
    const [pagination, setPagination] = useState<Pagination>();
    const [showFilters, setShowFilters] = useState(false);
    const [loading, setLoading] = useState(true);
    const [failed, setFailed] = useState(false);

    useEffect(() => {
        let active = true;
        const paging = new PagingParams(request.page);
        const params = new URLSearchParams({
            pageNumber: String(paging.pageNumber),
            pageSize: String(paging.pageSize),
            sorting: request.sorting
        });
        if (request.knownAt) params.set("knownAt", request.knownAt);
        if (request.name) {
            params.set("name", request.name);
        }

        agent.Terms.list(params).then(result => {
            if (!active) return;
            setTerms(previous => request.page === 1 ? result.data : [...previous, ...result.data]);
            setPagination(result.pagination);
            setLoading(false);
        }).catch(() => {
            if (!active) return;
            setFailed(true);
            setLoading(false);
        });

        return () => { active = false; };
    }, [request]);

    function search() {
        if (!validKnownAt) return;
        setShowFilters(false);

        const params = new URLSearchParams({ sorting });
        if (historical) {
            const knownAt = localDateTime(request.knownAt) === knownAtLocal ? request.knownAt : knownAtDate.toISOString();
            params.set("knownAt", knownAt);
        }
        if (name.trim()) {
            params.set("name", name.trim());
        }

        const nextSearch = "?" + params.toString();
        if (nextSearch !== searchParams) {
            history.push({ pathname: "/glossary", search: nextSearch });
            return;
        }

        setTerms([]);
        setPagination(undefined);
        setFailed(false);
        setLoading(true);
        setRequest({ ...request, page: 1 });
    }

    function retry() {
        setFailed(false);
        setLoading(true);
        setRequest({ ...request });
    }

    function loadMore() {
        if (loading || failed || !pagination || pagination.currentPage >= pagination.totalPages) return;
        setLoading(true);
        const nextPage = pagination.currentPage + 1;
        setRequest(previous => previous === request ? { ...previous, page: nextPage } : previous);
    }

    return (
        <Grid stackable className="glossary-grid">
            <Grid.Column width={10}>
                <div style={{ display: "flex", flexWrap: "wrap", alignItems: "center",
                    justifyContent: "space-between", gap: "0.5em", marginBottom: "1em" }}>
                    <Header as="h1" style={{ margin: 0 }}>Glossary</Header>
                    <Button className="glossary-toggle" icon="filter" aria-label="Toggle filters"
                        aria-controls="glossary-controls" aria-expanded={showFilters}
                        onClick={() => setShowFilters(!showFilters)} />
                    {!request.knownAt && <Link className="ui button" to={{ pathname: "/glossary/new", search: searchParams }}>
                        Create term
                    </Link>}
                </div>
                {request.knownAt && <Message info content="Historical snapshot. Read-only." />}
                <InfiniteScroll pageStart={0} initialLoad={false} loadMore={loadMore}
                    hasMore={!loading && !failed && !!pagination && pagination.currentPage < pagination.totalPages}>
                    <List divided className="glossary-list">
                        {terms.map(term => (
                            <List.Item key={term.id} style={{ overflowWrap: "anywhere" }}>
                                <List.Header as={Link} to={{ pathname: `/glossary/${term.id}`, search: searchParams }}>
                                    {term.name}
                                </List.Header>
                                {term.description && <List.Description className="glossary-preview">
                                    {term.description}
                                </List.Description>}
                            </List.Item>
                        ))}
                    </List>
                </InfiniteScroll>
                {loading && <Loader active inline="centered">Loading terms</Loader>}
                {failed && (
                    <Message negative>
                        <p>Unable to load terms.</p>
                        <Button type="button" onClick={retry}>Retry</Button>
                    </Message>
                )}
                {!loading && !failed && terms.length === 0 && <p>No terms found.</p>}
            </Grid.Column>
            <Grid.Column width={6} id="glossary-controls" className={showFilters ? "glossary-controls open" : "glossary-controls"}>
                <Form onSubmit={search}>
                    <Header as="h2" icon="clock" color="teal" content="Glossary view" />
                    <Form.Field>
                        <label htmlFor="glossary-known-at-mode">Known at</label>
                        <select id="glossary-known-at-mode" value={historical ? "historical" : "current"}
                            onChange={event => setHistorical(event.target.value === "historical")}>
                            <option value="current">Current knowledge</option>
                            <option value="historical">Historical snapshot</option>
                        </select>
                    </Form.Field>
                    {historical && <Form.Field>
                        <label htmlFor="glossary-known-at">Known at date and time (local)</label>
                        <input id="glossary-known-at" type="datetime-local" step="1" required
                            value={knownAtLocal} onChange={event => setKnownAtLocal(event.target.value)} />
                    </Form.Field>}
                    <Header as="h2" icon="filter" color="teal" content="Filters" />
                    <Form.Field>
                        <label htmlFor="glossary-name-filter">Name contains</label>
                        <input id="glossary-name-filter" value={name} onChange={event => setName(event.target.value)} />
                    </Form.Field>
                    <fieldset style={{ border: 0, margin: 0, padding: 0 }}>
                        <legend>Sorting</legend>
                        <Form.Field>
                            <label>
                                <input type="radio" name="glossary-sorting" checked={sorting === "name"}
                                    onChange={() => setSorting("name")} /> Name
                            </label>
                        </Form.Field>
                        <Form.Field>
                            <label>
                                <input type="radio" name="glossary-sorting" checked={sorting === "created"}
                                    onChange={() => setSorting("created")} /> Newest first
                            </label>
                        </Form.Field>
                    </fieldset>
                    <Button type="submit" floated="right" disabled={!validKnownAt}>Search</Button>
                </Form>
            </Grid.Column>
        </Grid>
    );
}
