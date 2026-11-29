import React, { useEffect, useState } from "react";
import InfiniteScroll from "react-infinite-scroller";
import { Button, Form, Grid, Header, List, Loader, Message } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { PersonSummary } from "../../app/models/person";
import { Pagination, PagingParams } from "../../app/models/pagination";

type Sorting = "name" | "created";

export default function PeopleDashboard() {
    const [name, setName] = useState("");
    const [sorting, setSorting] = useState<Sorting>("name");
    const [request, setRequest] = useState<{ name: string; sorting: Sorting; page: number }>({
        name: "", sorting: "name", page: 1
    });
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
            sorting: request.sorting
        });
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

    function search() {
        setPeople([]);
        setPagination(undefined);
        setFailed(false);
        setLoading(true);
        setRequest({ name: name.trim(), sorting, page: 1 });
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
                <Header as="h1" content="People" />
                <InfiniteScroll pageStart={0} initialLoad={false} loadMore={loadMore}
                    hasMore={!loading && !failed && !!pagination && pagination.currentPage < pagination.totalPages}>
                    <List divided>
                        {people.map(person => (
                            <List.Item key={person.id}>
                                <List.Header>
                                    {person.archiveId
                                        ? `${person.firstName ?? ""} ${person.surname ?? ""}`.trim() || "Unnamed person"
                                        : "No profile for this date"}
                                </List.Header>
                            </List.Item>
                        ))}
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
                <Header as="h2" icon="filter" attached color="teal" content="Filters" />
                <Form onSubmit={search}>
                    <Form.Field>
                        <label htmlFor="people-name-filter">Name contains</label>
                        <input id="people-name-filter" value={name} onChange={event => setName(event.target.value)} />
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
                    <Button type="submit" floated="right">Search</Button>
                </Form>
            </Grid.Column>
        </Grid>
    );
}
