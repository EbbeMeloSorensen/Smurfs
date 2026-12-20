import React, { useEffect, useMemo, useState } from "react";
import { Link, useHistory, useLocation } from "react-router-dom";
import { Button, Form, Header, Message, Segment } from "semantic-ui-react";
import agent from "../../app/api/agent";
import MapView from "./MapView";
import { localDateTime } from "../localDateTime";
import "./map.css";

type Layer = "Places" | "Photos";

export interface Marker {
    layer: Layer;
    id: string;
    label: string;
    latitude: number;
    longitude: number;
}

export interface Viewport {
    center: number[];
    zoom: number;
}

interface Settings {
    Places: boolean;
    Photos: boolean;
    name: string;
    knownAt: string;
    viewport?: Viewport;
}

function useMarkers(layer: Layer, knownAt: string) {
    const [attempt, retry] = useState(0);
    const [result, setResult] = useState<{ knownAt: string; attempt: number; markers: Marker[]; failed: boolean }>();
    useEffect(() => {
        let active = true;
        async function load() {
            const markers: Marker[] = [];
            for (let page = 1; active; page++) {
                const params = new URLSearchParams({ pageNumber: String(page), pageSize: "50" });
                if (knownAt) params.set("knownAt", knownAt);
                const { data, pagination } = await agent[layer].list(params);
                for (const item of data) {
                    const { id, latitude, longitude } = item;
                    if (latitude == null || longitude == null ||
                        !(Math.abs(latitude) <= 90 && Math.abs(longitude) <= 180)) continue;
                    const label = "name" in item ? item.name : item.title?.trim() || item.filePath;
                    markers.push({ layer, id, label, latitude, longitude });
                }
                if (page >= pagination.totalPages) break;
            }
            if (active) setResult({ knownAt, attempt, markers, failed: false });
        }
        load().catch(() => {
            if (active) setResult({ knownAt, attempt, markers: [], failed: true });
        });
        return () => { active = false; };
    }, [layer, knownAt, attempt]);

    const current = result?.knownAt === knownAt && result.attempt === attempt ? result : undefined;
    return { markers: current?.markers, loading: !current, failed: current?.failed, retry: () => retry(attempt + 1) };
}

export default function MapDashboard() {
    const history = useHistory();
    const { state } = useLocation<Settings | undefined>();
    const settings = state ?? { Places: true, Photos: true, knownAt: "", name: "" };
    const { Places, Photos, knownAt, name } = settings;
    const [draft, setDraft] = useState(name);
    const [instant, setInstant] = useState(localDateTime(knownAt));
    const [selected, select] = useState<Marker[]>([]);
    const [fit, setFit] = useState(0);
    const places = useMarkers("Places", knownAt);
    const photos = useMarkers("Photos", knownAt);
    const loading = (Places && places.loading) || (Photos && photos.loading);
    const markers = useMemo(() => [
        ...(Places ? places.markers ?? [] : []),
        ...(Photos ? photos.markers ?? [] : [])
    ].filter(marker => marker.label.toLowerCase().includes(name.toLowerCase())),
    [Places, Photos, places.markers, photos.markers, name]);

    function update(changes: Partial<Settings>) {
        history.replace("/map", { ...settings, ...changes });
    }

    function search() {
        const snapshot = !instant ? "" : instant === localDateTime(knownAt) ? knownAt : new Date(instant).toISOString();
        update({ name: draft.trim(), knownAt: snapshot, viewport: undefined });
        select([]);
        setFit(value => value + 1);
    }

    return <>
        <Header as="h1">Map</Header>
        <div className="map-layout">
            <div className="map-frame">
                <MapView markers={markers} viewport={settings.viewport} onMove={viewport => update({ viewport })}
                    onSelect={select} fit={fit} loading={loading} />
                {!!selected.length && <Segment className="map-popup">
                    <Button floated="right" icon="close" aria-label="Close selection" onClick={() => select([])} />
                    {selected.map(marker => <p key={marker.layer + marker.id}>
                        <Link to={{
                            pathname: "/" + marker.layer.toLowerCase() + "/" + marker.id,
                            search: knownAt ? "?knownAt=" + encodeURIComponent(knownAt) : "",
                            state: { map: settings }
                        }}>{marker.label}</Link>
                        <br />{marker.layer} · {marker.latitude}, {marker.longitude}
                    </p>)}
                </Segment>}
            </div>
            <div>
                <Segment>
                    <Header as="h3">Layers</Header>
                    {(["Places", "Photos"] as const).map(layer => {
                        const data = layer === "Places" ? places : photos;
                        return <div key={layer} className="map-layer">
                            <label><input type="checkbox" checked={settings[layer]} onChange={() => {
                                select([]);
                                update({ [layer]: !settings[layer] });
                            }} /><span className={layer} />{layer}</label>
                            {settings[layer] && (data.loading ? "Loading…" : data.failed ?
                                <Button size="mini" onClick={data.retry}>Retry {layer}</Button> :
                                markers.filter(marker => marker.layer === layer).length)}
                        </div>;
                    })}
                    <Button fluid disabled={!markers.length} onClick={() => setFit(value => value + 1)}>Zoom to fit</Button>
                </Segment>
                <Segment>
                    <Form onSubmit={search}>
                        <Form.Field>
                            <label htmlFor="map-time">Known at (local time)</label>
                            <input type="datetime-local" step="1" id="map-time" value={instant}
                                onChange={event => setInstant(event.target.value)} />
                        </Form.Field>
                        <Form.Field>
                            <label htmlFor="map-name">Name contains</label>
                            <input id="map-name" value={draft} onChange={event => setDraft(event.target.value)} />
                        </Form.Field>
                        <Button type="submit" primary>Search</Button>
                        <Button type="button" onClick={() => {
                            setInstant("");
                            setDraft("");
                            select([]);
                            update({ knownAt: "", name: "", viewport: undefined });
                            setFit(value => value + 1);
                        }}>Reset</Button>
                    </Form>
                </Segment>
                {knownAt && <Message info content="Historical snapshot. Read-only." />}
                {!loading && !markers.length && <Message content={!Places && !Photos ?
                    "Select a layer to show markers." : "No matching markers to display."} />}
            </div>
        </div>
    </>;
}
