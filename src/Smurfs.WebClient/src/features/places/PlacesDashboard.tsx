import React from "react";
import agent from "../../app/api/agent";
import EncyclopediaList from "../EncyclopediaList";

export default function PlacesDashboard() {
    return <EncyclopediaList title="Places" path="/places" noun="place" list={agent.Places.list} />;
}
