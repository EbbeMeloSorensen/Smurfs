import React, { useEffect, useState } from "react";
import InfiniteScroll from "react-infinite-scroller";
import { Link, useHistory, useLocation } from "react-router-dom";
import { Button, Form, Grid, Header, List, Loader, Message } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { PersonSummary, personName } from "../../app/models/person";
import { Pagination, PagingParams } from "../../app/models/pagination";

type Sorting = "name" | "created";

function localDateTime(instant: string) {
    const date = new Date(instant);
    if (!Number.isFinite(date.getTime())) return "";
    return new Date(date.getTime() - date.getTimezoneOffset() * 60_000).toISOString().slice(0, 19);
}

export default function PeopleDashboard() {
    const location = useLocation();
    return <PeopleSearch key={location.search} searchParams={location.search} />;
}

function PeopleSearch({ searchParams }: { searchParams: string }) {
    const history = useHistory();
    const [request, setRequest] = useState(() => {
        const params = new URLSearchParams(searchParams);
        const sorting: Sorting = params.get("sorting") === "created" ? "created" : "name";
        return {
            name: params.get("fullName") ?? "",
            validOn: params.get("validOn") || new Date().toISOString().slice(0, 10),
            sorting,
            knownAt: params.get("knownAt") ?? "",
            includeDead: params.get("includeDead") === "true",
            page: 1
        };
    });
    const [name, setName] = useState(request.name);
    const [validOn, setValidOn] = useState(request.validOn);
    const today = new Date().toISOString().slice(0, 10);
    const [historical, setHistorical] = useState(!!request.knownAt);
    const [knownAtLocal, setKnownAtLocal] = useState(() => localDateTime(request.knownAt || new Date().toISOString()));
    const knownAtDate = new Date(knownAtLocal);
    const validKnownAt = !historical || Number.isFinite(knownAtDate.getTime());
    const [includeDead, setIncludeDead] = useState(request.includeDead);
    const [sorting, setSorting] = useState(request.sorting);
    const [people, setPeople] = useState<PersonSummary[]>([]);
    const [pagination, setPagination] = useState<Pagination>();
    const [loading, setLoading] = useState(true);
    const [failed, setFailed] = useState(false);

    useEffect(() => {
        let active = true;
        const paging = new PagingParams(request.page);
        const params = new URLSearchParams({
            pageNumber: String(paging.pageNumber),
            pageSize: String(paging.pageSize),
            sorting: request.sorting,
            validOn: request.validOn
        });
        if (request.knownAt) params.set("knownAt", request.knownAt);
        if (request.includeDead) params.set("includeDead", "true");
        if (request.name) {
            params.set("fullName", request.name);
        }

        agent.People.list(params).then(result => {
            if (!active) return;
            setPeople(previous => request.page === 1 ? result.data : [...previous, ...result.data]);
            setPagination(result.pagination);
            setLoading(false);
        }).catch(() => {
            if (!active) return;
            setFailed(true);
            setLoading(false);
        });

        return () => { active = false; };
    }, [request]);

    const detailsParams = new URLSearchParams({ validOn: request.validOn, sorting: request.sorting });
    if (request.knownAt) detailsParams.set("knownAt", request.knownAt);
    if (request.includeDead) detailsParams.set("includeDead", "true");
    if (request.name) {
        detailsParams.set("fullName", request.name);
    }

    function search() {
        if (!validOn || !validKnownAt) return;

        const params = new URLSearchParams({ validOn, sorting });
        if (historical) {
            const knownAt = localDateTime(request.knownAt) === knownAtLocal ? request.knownAt : knownAtDate.toISOString();
            params.set("knownAt", knownAt);
        }
        if (includeDead) params.set("includeDead", "true");
        if (name.trim()) {
            params.set("fullName", name.trim());
        }

        const nextSearch = "?" + params.toString();
        if (nextSearch !== searchParams) {
            history.push({ pathname: "/people", search: nextSearch });
            return;
        }

        setPeople([]);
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
        <Grid stackable>
            <Grid.Column width={10}>
                <div style={{ display: "flex", flexWrap: "wrap", alignItems: "center",
                    justifyContent: "space-between", gap: "0.5em", marginBottom: "1em" }}>
                    <Header as="h1" style={{ margin: 0 }}>People</Header>
                    {!request.knownAt && <div className="person-actions">
                        <Link className="ui button" to={{ pathname: "/people/new", search: searchParams }}>Create person</Link>
                        <Link className="ui button" to={{ pathname: "/people/data", search: searchParams }}>Data tools</Link>
                    </div>}
                </div>
                <InfiniteScroll pageStart={0} initialLoad={false} loadMore={loadMore}
                    hasMore={!loading && !failed && !!pagination && pagination.currentPage < pagination.totalPages}>
                    <List divided>
                        {people.map(person => {
                            const { validTo } = person;
                            const deceased = !!validTo && validTo !== "9999-12-31" && validTo <= request.validOn;

                            return (
                                <List.Item key={person.id}>
                                    <List.Header as={Link} to={{ pathname: `/people/${person.id}`, search: "?" + detailsParams.toString() }}>
                                        {person.archiveId ? personName(person) : "No profile for this date"}
                                        {deceased && <>{" "}
                                            <svg role="img" aria-label="Deceased" width="1.15em" height="1.15em"
                                                viewBox="0 0 24 24" style={{ verticalAlign: "text-bottom" }}>
                                                <title>Deceased</title>
                                                <path fill="white" stroke="black" strokeWidth="0.8" strokeLinejoin="round"
                                                    d="M12 2.5a8.5 8.5 0 0 0-8.5 8.5c0 3 1.7 5.2 4.5 6.3v3.2h8v-3.2c2.8-1.1 4.5-3.3 4.5-6.3A8.5 8.5 0 0 0 12 2.5Z" />
                                                <circle cx="8.5" cy="11.5" r="1.55" />
                                                <circle cx="15.5" cy="11.5" r="1.55" />
                                                <path d="m12 13.7-1 1.8h2Z" />
                                            </svg>
                                        </>}
                                    </List.Header>
                                </List.Item>
                            );
                        })}
                    </List>
                </InfiniteScroll>
                {loading && <Loader active inline="centered">Loading people</Loader>}
                {failed && (
                    <Message negative>
                        <p>Unable to load people.</p>
                        <Button type="button" onClick={retry}>Retry</Button>
                    </Message>
                )}
                {!loading && !failed && people.length === 0 && <p>No people found.</p>}
            </Grid.Column>
            <Grid.Column width={6}>
                <Form onSubmit={search}>
                    <Header as="h2" icon="clock" color="teal" content="Bitemporal view" />
                    <Form.Field>
                        <label htmlFor="people-valid-on">Valid on</label>
                        <div style={{ display: "flex", gap: "0.5em" }}>
                            <input id="people-valid-on" type="date" min="0001-01-01" max="9999-12-31" required
                                style={{ minWidth: 0 }} value={validOn} onChange={event => setValidOn(event.target.value)} />
                            {validOn !== today && (
                                <Button type="button" style={{ flexShrink: 0, margin: 0 }} onClick={() => setValidOn(today)}>
                                    Today
                                </Button>
                            )}
                        </div>
                    </Form.Field>
                    <Form.Field>
                        <label htmlFor="people-known-at-mode">Known at</label>
                        <select id="people-known-at-mode" value={historical ? "historical" : "current"}
                            onChange={event => setHistorical(event.target.value === "historical")}>
                            <option value="current">Current knowledge</option>
                            <option value="historical">Historical snapshot</option>
                        </select>
                    </Form.Field>
                    {historical && <Form.Field>
                        <label htmlFor="people-known-at">Known at date and time (local)</label>
                        <input id="people-known-at" type="datetime-local" step="1" required
                            value={knownAtLocal} onChange={event => setKnownAtLocal(event.target.value)} />
                    </Form.Field>}
                    <Header as="h2" icon="filter" color="teal" content="Filters" />
                    <Form.Field>
                        <label htmlFor="people-name-filter">Name contains</label>
                        <input id="people-name-filter" value={name} onChange={event => setName(event.target.value)} />
                    </Form.Field>
                    <Form.Field>
                        <label>
                            <input type="checkbox" checked={includeDead} onChange={event => setIncludeDead(event.target.checked)} />
                            {" "}Include dead
                        </label>
                    </Form.Field>
                    <fieldset style={{ border: 0, margin: 0, padding: 0 }}>
                        <legend>Sorting</legend>
                        <Form.Field>
                            <label>
                                <input type="radio" name="people-sorting" checked={sorting === "name"}
                                    onChange={() => setSorting("name")} /> Name
                            </label>
                        </Form.Field>
                        <Form.Field>
                            <label>
                                <input type="radio" name="people-sorting" checked={sorting === "created"}
                                    onChange={() => setSorting("created")} /> Newest first
                            </label>
                        </Form.Field>
                    </fieldset>
                    <Button type="submit" floated="right" disabled={!validOn || !validKnownAt}>Search</Button>
                </Form>
            </Grid.Column>
        </Grid>
    );
}
