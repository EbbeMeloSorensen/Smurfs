import React from "react";
import agent from "../../app/api/agent";
import { Photo } from "../../app/models/photo";
import { captureText } from "./captureDate";
import EncyclopediaList from "../EncyclopediaList";

export default function PhotosDashboard() {
    return <EncyclopediaList<Photo> summary={captureText} title="Photos" path="/photos" noun="photo" primaryField="filePath"
        list={agent.Photos.list} />;
}
