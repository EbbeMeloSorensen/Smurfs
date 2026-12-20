import React, { useEffect, useState } from "react";
import { Link, Redirect, useHistory, useLocation, useParams } from "react-router-dom";
import { Button, Form, Header, Loader, Message, Segment } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { Place } from "../../app/models/place";

function coordinate(value: string) {
    const input = value.trim().replace(",", ".");
    if (!input) return null;
    return /^[+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?$/.test(input) ? Number(input) : NaN;
}

export default function PlaceDetails() {
    const { id } = useParams<{ id?: string }>();
    const { search } = useLocation();
    const knownAt = new URLSearchParams(search).get("knownAt") || undefined;
    if (!id && knownAt) return <Redirect to={{ pathname: "/places", search }} />;
    return <PlacePage key={id + search} id={id} search={search} knownAt={knownAt} />;
}

function PlacePage({ id, search, knownAt }: { id?: string; search: string; knownAt?: string }) {
    const history = useHistory();
    const { state } = useLocation<{ map?: object }>();
    const list = state?.map ? { pathname: "/map", state: state.map } : { pathname: "/places", search };
    const [place, setPlace] = useState<Place>();
    const [editing, setEditing] = useState(!id);
    const [name, setName] = useState("");
    const [latitude, setLatitude] = useState("");
    const [longitude, setLongitude] = useState("");
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState("");
    const [conflict, setConflict] = useState(false);
    const [attempt, setAttempt] = useState(0);

    useEffect(() => {
        if (!id) return;
        let active = true;
        agent.Places.details(id, knownAt).then(result => {
            if (active) setPlace(result);
        }).catch(() => {
            if (active) setError("Unable to load this place.");
        });
        return () => { active = false; };
    }, [id, knownAt, attempt]);

    function reload() {
        setError("");
        setPlace(undefined);
        setConflict(false);
        setEditing(false);
        setAttempt(previous => previous + 1);
    }

    const content = { name: name.trim(), latitude: coordinate(latitude), longitude: coordinate(longitude) };
    const invalidLatitude = content.latitude !== null && !(Math.abs(content.latitude) <= 90);
    const invalidLongitude = content.longitude !== null && !(Math.abs(content.longitude) <= 180);
    const unchanged = place && content.name === place.name && content.latitude === (place.latitude ?? null)
        && content.longitude === (place.longitude ?? null);
    const cannotSave = busy || !!knownAt || !content.name || invalidLatitude || invalidLongitude || unchanged || conflict;

    async function save() {
        if (cannotSave) return;
        setBusy(true);
        setError("");
        try {
            if (place) {
                await agent.Places.update(place.id, { ...content, expectedArchiveId: place.archiveId });
                reload();
            } else {
                await agent.Places.create(content);
            }
        } catch (reason: any) {
            if (reason?.response?.status === 409) {
                setConflict(true);
                setError("This place has changed. Copy any edits you want to keep before reloading.");
            } else {
                setError("Unable to save this place. Please try again.");
            }
            return;
        } finally {
            setBusy(false);
        }

        if (!place) history.push(list);
    }

    async function deletePlace() {
        if (!place || knownAt || busy || !window.confirm(`Delete ${place.name} from Places?`)) return;
        setBusy(true);
        setError("");
        try {
            await agent.Places.delete(place.id);
            history.replace(list);
        } catch {
            setError("Unable to delete this place. Please try again.");
            setBusy(false);
        }
    }

    return (
        <Segment.Group style={{ overflowWrap: "anywhere" }}>
            <Segment>
                <Header as="h1">{editing ? (id ? "Edit place" : "Create place") : place?.name ?? "Place details"}</Header>
                <Link to={list}>Back to {state?.map ? "Map" : "Places"}</Link>
                {knownAt && <Message info content={`Historical snapshot. Known at ${new Date(knownAt).toLocaleString()}. Read-only.`} />}
            </Segment>
            <Segment>
                {error && <Message negative>
                    <p>{error}</p>
                    {(conflict || (id && !place)) && <Button onClick={reload}>{conflict ? "Reload place" : "Retry"}</Button>}
                </Message>}
                {editing ? (
                    <Form onSubmit={save}>
                        <Form.Field required>
                            <label htmlFor="place-name">Name</label>
                            <input id="place-name" required value={name} disabled={busy}
                                onChange={event => setName(event.target.value)} />
                        </Form.Field>
                        <Form.Field error={invalidLatitude}>
                            <label htmlFor="place-latitude">Latitude</label>
                            <input id="place-latitude" inputMode="decimal" value={latitude} disabled={busy}
                                placeholder="−90 to 90" aria-invalid={invalidLatitude}
                                onChange={event => setLatitude(event.target.value)} />
                            {invalidLatitude && <p role="alert">Enter a latitude between -90 and 90 degrees.</p>}
                        </Form.Field>
                        <Form.Field error={invalidLongitude}>
                            <label htmlFor="place-longitude">Longitude</label>
                            <input id="place-longitude" inputMode="decimal" value={longitude} disabled={busy}
                                placeholder="−180 to 180" aria-invalid={invalidLongitude}
                                onChange={event => setLongitude(event.target.value)} />
                            {invalidLongitude && <p role="alert">Enter a longitude between -180 and 180 degrees.</p>}
                        </Form.Field>
                        <Button primary type="submit" disabled={cannotSave} loading={busy}>
                            {id ? "Save changes" : "Create place"}
                        </Button>
                        <Button type="button" disabled={busy} onClick={() => {
                            if (!id) history.replace(list);
                            else if (conflict) reload();
                            else { setEditing(false); setError(""); }
                        }}>Cancel</Button>
                    </Form>
                ) : place ? (
                    <>
                        <Header as="h3">Latitude</Header>
                        <p>{place.latitude ?? "Unknown"}</p>
                        <Header as="h3">Longitude</Header>
                        <p>{place.longitude ?? "Unknown"}</p>
                        {!knownAt && <div className="person-actions">
                            <Button primary disabled={busy} onClick={() => {
                                setError("");
                                setName(place.name);
                                setLatitude(place.latitude?.toString() ?? "");
                                setLongitude(place.longitude?.toString() ?? "");
                                setEditing(true);
                            }}>Edit place</Button>
                            <Button negative disabled={busy} loading={busy} onClick={deletePlace}>Delete place</Button>
                        </div>}
                    </>
                ) : !error && <Loader active inline="centered">Loading place</Loader>}
            </Segment>
        </Segment.Group>
    );
}
