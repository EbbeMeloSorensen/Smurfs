import React, { useEffect, useRef } from "react";
import Map from "ol/Map";
import View from "ol/View";
import Feature from "ol/Feature";
import Point from "ol/geom/Point";
import TileLayer from "ol/layer/Tile";
import VectorLayer from "ol/layer/Vector";
import OSM from "ol/source/OSM";
import VectorSource from "ol/source/Vector";
import { boundingExtent } from "ol/extent";
import { fromLonLat } from "ol/proj";
import { Circle, Fill, Stroke, Style } from "ol/style";
import { defaults } from "ol/control";
import "ol/ol.css";
import type { Marker, Viewport } from "./MapDashboard";

interface Props {
    markers: Marker[];
    viewport?: Viewport;
    onMove: (viewport: Viewport) => void;
    onSelect: (markers: Marker[]) => void;
    fit: number;
    loading: boolean;
}

function layer(color: string, radius: number) {
    return new VectorLayer({
        source: new VectorSource(),
        style: new Style({ image: new Circle({
            radius, fill: new Fill({ color }), stroke: new Stroke({ color: "white", width: 2 })
        }) })
    });
}

export default function MapView(props: Props) {
    const target = useRef<HTMLDivElement>(null);
    const latest = useRef(props);
    latest.current = props;
    const engine = useRef<ReturnType<typeof createMap>>();
    const fitted = useRef(props.viewport ? props.fit : -1);

    useEffect(() => {
        const instance = createMap(target.current!, latest.current.viewport);
        engine.current = instance;
        const { map, view } = instance;
        map.on("singleclick", event => {
            const hits = map.getFeaturesAtPixel(event.pixel, { hitTolerance: 5 });
            latest.current.onSelect(hits.map(feature => feature.get("marker")));
        });
        map.on("moveend", () => {
            if (latest.current.loading && fitted.current < 0) return;
            latest.current.onMove({ center: view.getCenter()!, zoom: view.getZoom()! });
        });
        return () => map.dispose();
    }, []);

    const { markers, loading, fit } = props;
    useEffect(() => {
        const { Places, Photos, view } = engine.current!;
        Places.clear();
        Photos.clear();
        const points = markers.map(marker => {
            const point = fromLonLat([marker.longitude, Math.max(-85.051129, Math.min(85.051129, marker.latitude))]);
            const source = marker.layer === "Places" ? Places : Photos;
            source.addFeature(new Feature({ geometry: new Point(point), marker }));
            return point;
        });
        if (!loading && points.length && fitted.current !== fit) {
            view.fit(boundingExtent(points), { padding: [45, 45, 45, 45], maxZoom: 16 });
            fitted.current = fit;
        }
    }, [markers, loading, fit]);

    return <div ref={target} className="map-canvas" tabIndex={0} aria-label="Places and photos map" />;
}

function createMap(target: HTMLElement, viewport?: Viewport) {
    const places = layer("#1765b6", 11);
    const photos = layer("#128452", 7);
    const view = new View({
        center: viewport?.center ?? fromLonLat([11, 55.8]),
        zoom: viewport?.zoom ?? 6,
        enableRotation: false
    });
    const map = new Map({
        target, view,
        controls: defaults({ attributionOptions: { collapsible: false } }),
        layers: [new TileLayer({ source: new OSM() }), places, photos]
    });
    return { map, view, Places: places.getSource()!, Photos: photos.getSource()! };
}
