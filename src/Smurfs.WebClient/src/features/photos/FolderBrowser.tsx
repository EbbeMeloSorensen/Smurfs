import React, { useState } from "react";
import { Link } from "react-router-dom";
import agent from "../../app/api/agent";
import { PhotoFolder } from "../../app/models/photo";
import BulkEditor from "./BulkEditor";

export default function FolderBrowser({ knownAt, done }: { knownAt: string; done: () => void }) {
    const [folders, setFolders] = useState<PhotoFolder[]>();
    const [query, setQuery] = useState("");
    const [busy, setBusy] = useState(false);
    const [failed, setFailed] = useState(false);
    const [active, setActive] = useState<PhotoFolder>();
    async function load() {
        setBusy(true);
        setFailed(false);
        try { setFolders(await agent.Photos.folders(knownAt)); }
        catch { setFailed(true); }
        finally { setBusy(false); }
    }

    return <div style={{ marginBottom: 14 }}>
        <button className="ui basic button" disabled={busy} onClick={() => {
            if (folders) { setFolders(undefined); setActive(undefined); }
            else load();
        }}>{folders ? "Close folders" : "Browse folders"}</button>
        {failed && <p role="alert">Could not load folders. Try again.</p>}
        {folders && <div className="ui segment">
            <h3>Managed folders</h3>
            <p>All managed photos grouped by expected placement, independent of list filters.</p>
            {active ? <>
                <button className="ui button" onClick={() => setActive(undefined)}>Back to folders</button>
                <h4>{active.path} · {active.members.length}</h4>
                <ul style={{ maxHeight: 240, overflow: "auto" }}>
                    {active.members.map(m => <li key={m.id}>
                        <Link to={"/photos/" + m.id + (knownAt ? "?knownAt=" + encodeURIComponent(knownAt) : "")}>
                            {m.filePath}</Link>{m.pending && " · Relocation pending"}
                    </li>)}
                </ul>
                {!knownAt && (active.members.length > 1000 ? <p>Use smaller selections for groups above 1,000.</p> :
                    <BulkEditor selection={Object.fromEntries(active.members.map(m => [m.id, m.archiveId]))}
                        sourceFolder={active.path} done={done} />)}
            </> : <>
                <input aria-label="Filter folders" placeholder="Year or folder name" value={query} onChange={e => setQuery(e.target.value)} />
                {!folders.length && <p>No managed photos.</p>}
                <ul style={{ maxHeight: 360, overflow: "auto" }}>
                    {folders.filter(f => f.path.toLowerCase().includes(query.toLowerCase())).map(f =>
                        <li key={f.path}><button className="ui basic button" onClick={() => setActive(f)}>
                            {f.path} · {f.members.length}{!knownAt && " · " + f.members.filter(m => m.pending).length + " pending"}
                        </button></li>)}
                </ul>
            </>}
        </div>}
    </div>;
}
