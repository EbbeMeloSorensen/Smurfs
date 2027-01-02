import CaptureFilter, { captureQuery, readCapture } from "./photos/CaptureFilter";
import { localDateTime } from "./localDateTime";
import React, { useEffect, useState } from "react";
import InfiniteScroll from "react-infinite-scroller";
import { Link, useHistory, useLocation } from "react-router-dom";
import { Button, Form, Grid, Header, List, Loader, Message } from "semantic-ui-react";
import { PaginatedResult, Pagination, PagingParams } from "../app/models/pagination";

type Sorting = "name" | "filePath" | "created";

type NamedItem = { id: string } & ({ name: string } | { filePath: string });

interface Props<T extends NamedItem> {
    title: string;
    path: string;
    noun: string;
    primaryField?: "name" | "filePath";
    toolbar?: (items: T[], total: number, knownAt: string) => React.ReactNode;
    summary?: (item: T, historical: boolean) => React.ReactNode;
    list: (params: URLSearchParams) => Promise<PaginatedResult<T[]>>;
}

export default function EncyclopediaList<T extends NamedItem>(props: Props<T>) {
    const { search } = useLocation();
    return <Search key={search} {...props} searchParams={search} />;
}

function Search<T extends NamedItem>({ title, path, noun, list, summary, toolbar, primaryField = "name", searchParams }: Props<T> & { searchParams: string }) {
    const history = useHistory();
    const fieldLabel = primaryField === "filePath" ? "File path" : "Name";
    const [request, setRequest] = useState(() => {
        const params = new URLSearchParams(searchParams);
        const sorting: Sorting = params.get("sorting") === "created" ? "created" : primaryField;
        return {
            pending: primaryField === "filePath" && !params.get("knownAt") && params.get("pendingRelocation") === "true",
            capture: readCapture(primaryField === "filePath" ? params : new URLSearchParams()),
            name: params.get(primaryField) ?? "",
            title: primaryField === "filePath" ? params.get("title") ?? "" : "",
            sorting,
            knownAt: params.get("knownAt") ?? "",
            page: 1
        };
    });
    const [pending, setPending] = useState(request.pending);
    const [capture, setCapture] = useState(request.capture);
    const draft = captureQuery(capture);
    const invalidSearch = !!captureQuery(request.capture).error;
    const [name, setName] = useState(request.name);
    const [titleFilter, setTitleFilter] = useState(request.title);
    const [historical, setHistorical] = useState(!!request.knownAt);
    const [knownAtLocal, setKnownAtLocal] = useState(() => localDateTime(request.knownAt || new Date().toISOString()));
    const knownAtDate = new Date(knownAtLocal);
    const validKnownAt = !historical || Number.isFinite(knownAtDate.getTime());
    const [sorting, setSorting] = useState(request.sorting);
    const [items, setItems] = useState<T[]>([]);
    const [pagination, setPagination] = useState<Pagination>();
    const [showFilters, setShowFilters] = useState(invalidSearch);
    const [loading, setLoading] = useState(true);
    const [failed, setFailed] = useState(false);

    useEffect(() => {
        if (invalidSearch) return;
        let active = true;
        const paging = new PagingParams(request.page);
        const params = new URLSearchParams({
            pageNumber: String(paging.pageNumber),
            pageSize: String(paging.pageSize),
            sorting: request.sorting
        });
        if (request.pending) params.set("pendingRelocation", "true");
        if (request.knownAt) params.set("knownAt", request.knownAt);
        if (request.name) {
            params.set(primaryField, request.name);
        }

        if (request.title) params.set("title", request.title);

        captureQuery(request.capture).params.forEach((value, key) => params.set(key, value));
        list(params).then(result => {
            if (!active) return;
            setItems(previous => request.page === 1 ? result.data : [...previous, ...result.data]);
            setPagination(result.pagination);
            setLoading(false);
        }).catch(() => {
            if (!active) return;
            setFailed(true);
            setLoading(false);
        });

        return () => { active = false; };
    }, [request, list, primaryField, invalidSearch]);

    function search() {
        if (!validKnownAt || draft.error) return;
        setShowFilters(false);

        const params = new URLSearchParams({ sorting });
        if (historical) {
            const knownAt = localDateTime(request.knownAt) === knownAtLocal ? request.knownAt : knownAtDate.toISOString();
            params.set("knownAt", knownAt);
        }
        if (name.trim()) {
            params.set(primaryField, name.trim());
        }

        if (pending && !historical) params.set("pendingRelocation", "true");
        if (titleFilter.trim()) params.set("title", titleFilter.trim());

        draft.params.forEach((value, key) => params.set(key, value));
        const nextSearch = "?" + params.toString();
        if (nextSearch !== searchParams) {
            history.push({ pathname: path, search: nextSearch });
            return;
        }

        setItems([]);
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
        <Grid stackable className="encyclopedia-grid">
            <Grid.Column width={10}>
                <div style={{ display: "flex", flexWrap: "wrap", alignItems: "center",
                    justifyContent: "space-between", gap: "0.5em", marginBottom: "1em" }}>
                    <Header as="h1" style={{ margin: 0 }}>{title}</Header>
                    <Button className="encyclopedia-toggle" icon="filter" aria-label="Toggle filters"
                        aria-controls="encyclopedia-controls" aria-expanded={showFilters}
                        onClick={() => setShowFilters(!showFilters)} />
                    {!request.knownAt && <Link className="ui button" to={{ pathname: path + "/new", search: searchParams }}>
                        Create {noun}
                    </Link>}
                </div>
                {request.knownAt && <Message info content="Historical snapshot. Read-only." />}
                {request.pending && pagination && <p role="status">Pending relocations · {pagination.totalItems} matching photos</p>}
                {toolbar?.(items, pagination?.totalItems ?? 0, request.knownAt || "")}
                <InfiniteScroll pageStart={0} initialLoad={false} loadMore={loadMore}
                    hasMore={!loading && !failed && !!pagination && pagination.currentPage < pagination.totalPages}>
                    <List divided>
                        {items.map(item => (
                            <List.Item key={item.id} style={{ overflowWrap: "anywhere" }}>
                                <List.Header as={Link} to={{ pathname: `${path}/${item.id}`, search: searchParams }}>
                                    {"filePath" in item ? item.filePath : item.name}
                                </List.Header>
                                {summary && <List.Description>{summary(item, !!request.knownAt)}</List.Description>}
                            </List.Item>
                        ))}
                    </List>
                </InfiniteScroll>
                {invalidSearch && <Message negative content="Check the capture date filters and search again." />}
                {loading && !invalidSearch && <Loader active inline="centered">Loading {noun}s</Loader>}
                {failed && (
                    <Message negative>
                        <p>Unable to load {noun}s.</p>
                        <Button type="button" onClick={retry}>Retry</Button>
                    </Message>
                )}
                {!loading && !failed && items.length === 0 && <p>No {noun}s found.</p>}
            </Grid.Column>
            <Grid.Column width={6} id="encyclopedia-controls" className={showFilters ? "encyclopedia-controls open" : "encyclopedia-controls"}>
                <Form onSubmit={search}>
                    <Header as="h2" icon="clock" color="teal" content={title + " view"} />
                    <Form.Field>
                        <label htmlFor="encyclopedia-known-at-mode">Known at</label>
                        <select id="encyclopedia-known-at-mode" value={historical ? "historical" : "current"}
                            onChange={event => setHistorical(event.target.value === "historical")}>
                            <option value="current">Current knowledge</option>
                            <option value="historical">Historical snapshot</option>
                        </select>
                    </Form.Field>
                    {historical && <Form.Field>
                        <label htmlFor="encyclopedia-known-at">Known at date and time (local)</label>
                        <input id="encyclopedia-known-at" type="datetime-local" step="1" required
                            value={knownAtLocal} onChange={event => setKnownAtLocal(event.target.value)} />
                    </Form.Field>}
                    <Header as="h2" icon="filter" color="teal" content="Filters" />
                    <Form.Field>
                        <label htmlFor="encyclopedia-name-filter">{fieldLabel} contains</label>
                        <input id="encyclopedia-name-filter" value={name} onChange={event => setName(event.target.value)} />
                    </Form.Field>
                    {primaryField === "filePath" && <Form.Field>
                        <label htmlFor="encyclopedia-title-filter">Title contains</label>
                        <input id="encyclopedia-title-filter" value={titleFilter}
                            onChange={event => setTitleFilter(event.target.value)} />
                    </Form.Field>}
                    {primaryField === "filePath" && !historical && <Form.Field>
                        <label><input type="checkbox" checked={pending} onChange={event => setPending(event.target.checked)} /> Pending relocations only</label>
                    </Form.Field>}
                    {primaryField === "filePath" && <CaptureFilter value={capture} change={setCapture} />}
                    <fieldset style={{ border: 0, margin: 0, padding: 0 }}>
                        <legend>Sorting</legend>
                        <Form.Field>
                            <label>
                                <input type="radio" name="encyclopedia-sorting" checked={sorting === primaryField}
                                    onChange={() => setSorting(primaryField)} /> {fieldLabel}
                            </label>
                        </Form.Field>
                        <Form.Field>
                            <label>
                                <input type="radio" name="encyclopedia-sorting" checked={sorting === "created"}
                                    onChange={() => setSorting("created")} /> Newest first
                            </label>
                        </Form.Field>
                    </fieldset>
                    <Button type="submit" floated="right" disabled={!validKnownAt || !!draft.error}>Search</Button>
                </Form>
            </Grid.Column>
        </Grid>
    );
}
