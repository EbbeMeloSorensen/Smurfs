import React from "react";
import agent from "../../app/api/agent";
import EncyclopediaList from "../EncyclopediaList";

export default function PhotosDashboard() {
    return <EncyclopediaList title="Photos" path="/photos" noun="photo" primaryField="filePath"
        list={agent.Photos.list} />;
}
