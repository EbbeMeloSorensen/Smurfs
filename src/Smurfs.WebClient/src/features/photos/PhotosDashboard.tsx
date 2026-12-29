import React from "react";
import agent from "../../app/api/agent";
import { Photo } from "../../app/models/photo";
import { captureText } from "./captureDate";
import EncyclopediaList from "../EncyclopediaList";

export default function PhotosDashboard() {
    return <EncyclopediaList<Photo> summary={(photo, historical) => <>
        {captureText(photo)}
        {!historical && photo.differsFromExpectedFolder && <div>
            <strong>Relocation pending</strong>
            <div>Current path <code>{photo.managedRelativePath}</code></div>
            <div>Expected folder <code>{photo.expectedFolder}</code></div>
        </div>}
    </>} title="Photos" path="/photos" noun="photo" primaryField="filePath"
        list={agent.Photos.list} />;
}
