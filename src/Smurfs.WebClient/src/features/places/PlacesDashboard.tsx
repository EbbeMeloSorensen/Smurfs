import React from "react";
import { List } from "semantic-ui-react";
import agent from "../../app/api/agent";
import EncyclopediaList from "../EncyclopediaList";

export default function PlacesDashboard() {
    return <EncyclopediaList title="Places" path="/places" noun="place" list={agent.Places.list}
        preview={({ latitude, longitude }) => {
            const coordinates = [
                latitude != null && `Latitude: ${latitude}`,
                longitude != null && `Longitude: ${longitude}`
            ].filter(Boolean).join("  ·  ");
            return coordinates && <List.Description>{coordinates}</List.Description>;
        }} />;
}
