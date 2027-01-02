import React from "react";
import { useLocation } from "react-router-dom";
import FolderBrowser from "./FolderBrowser";
import BulkEditor from "./BulkEditor";
import agent from "../../app/api/agent";
import { Photo } from "../../app/models/photo";
import { captureText } from "./captureDate";
import EncyclopediaList from "../EncyclopediaList";

export default function PhotosDashboard() {
    return <Dashboard key={useLocation().search} />;
}

function Dashboard() {
    const [selected, select] = React.useState<Record<string, string>>({});
    const [revision, refresh] = React.useState(0);
    const { search } = useLocation();
    const [loading, setLoading] = React.useState(false);
    const [failed, setFailed] = React.useState(false);
    async function selectAll(total: number) {
        setLoading(true);
        setFailed(false);
        try {
            const params = new URLSearchParams(search);
            params.set("pageSize", "50");
            if (!params.has("sorting")) params.set("sorting", "filePath");
            const next: Record<string, string> = {};
            for (let page = 1; page <= total; page++) {
                params.set("pageNumber", String(page));
                const result = await agent.Photos.list(params);
                if (result.pagination.totalItems !== total || !result.data.length) throw new Error();
                result.data.forEach(row => next[row.id] = row.archiveId);
                if (page >= result.pagination.totalPages) break;
            }
            if (Object.keys(next).length !== total) throw new Error();
            select(next);
        } catch { setFailed(true); }
        finally { setLoading(false); }
    }
    const count = Object.keys(selected).length;
    return <EncyclopediaList<Photo> key={revision} toolbar={(items, total, knownAt) => <>
        <FolderBrowser knownAt={knownAt} done={() => { select({}); refresh(revision + 1); }} />
        {!knownAt && <>
        <div className="ui small buttons">
            <button type="button" className="ui button" disabled={!items.length || items.length > 1000}
                onClick={() => select(Object.fromEntries(items.map(p => [p.id, p.archiveId])))}>
                Select {total === items.length ? "all" : "loaded"} ({items.length})
            </button>
            <button type="button" className="ui button" disabled={!count} onClick={() => select({})}>Clear selection</button>
        </div>
        {total > items.length && total <= 1000 && <button className="ui button" disabled={loading}
            onClick={() => selectAll(total)}>Select all matching ({total})</button>}
        {failed && <p role="alert">Could not select the complete result. Refresh and retry.</p>}
        <p>{count} selected · 1,000 maximum · Changing filters resets selection.</p>
        {!!count && !loading && <BulkEditor key={JSON.stringify(selected)} selection={selected}
            done={() => { select({}); refresh(revision + 1); }} />}
        </>}
    </>} summary={(photo, historical) => <>
        {!historical && <label><input type="checkbox" checked={!!selected[photo.id]}
            disabled={count >= 1000 && !selected[photo.id]} onChange={event => {
                const next = { ...selected };
                if (event.target.checked) next[photo.id] = photo.archiveId;
                else delete next[photo.id];
                select(next);
            }} /> Select {photo.filePath}</label>}
        {captureText(photo)}
        {!historical && photo.differsFromExpectedFolder && <div>
            <strong>Relocation pending</strong>
            <div>Current path <code>{photo.managedRelativePath}</code></div>
            <div>Expected folder <code>{photo.expectedFolder}</code></div>
        </div>}
    </>} title="Photos" path="/photos" noun="photo" primaryField="filePath"
        list={agent.Photos.list} />;
}
