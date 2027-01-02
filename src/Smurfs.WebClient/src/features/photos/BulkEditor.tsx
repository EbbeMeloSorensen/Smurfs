import React, { useState } from "react";
import { v4 } from "uuid";
import agent from "../../app/api/agent";
import { CaptureDate, PhotoReview } from "../../app/models/photo";
import { parseCalendar } from "./captureDate";

interface Props {
    selection: Record<string, string>;
    sourceFolder?: string;
    done: () => void;
}

const labels = {
    title: "Title", description: "Description", category: "Category", photographer: "Photographer",
    source: "Source", copyright: "Copyright", captureDate: "Capture date",
    dateTakenEvidence: "Date evidence", desiredSubfolder: "Descriptive folder"
};

type Draft = Record<string, { mode: string; value: string }>;

function editsFor(draft: Draft) {
    return Object.entries(draft).filter(([, entry]) => entry.mode).map(([field, { mode, value }]) => {
        if (mode === "clear") return { field, mode };
        if (field !== "captureDate") return { field, mode, value };
        const [earliest, latest] = value.split("..");
        const precision: CaptureDate["precision"] = latest !== undefined ? "Range" :
            value.length === 4 ? "Year" : value.length === 7 ? "Month" : "Day";
        const date = parseCalendar({ mode: precision, period: value, earliest, latest }, {});
        if (!date || value.split("..").length > 2) throw new Error("Check the calendar date or range.");
        return { field, mode, date };
    });
}

export default function BulkEditor({ selection, sourceFolder, done }: Props) {
    const [draft, setDraft] = useState<Draft>({});
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState("");
    const [merge, setMerge] = useState(false);
    const [review, setReview] = useState<{ result: PhotoReview; batch: { operationId: string } }>();
    const [retry, setRetry] = useState<object>();
    const [saved, setSaved] = useState<number>();
    const result = review?.result;
    const changed = result?.rows.filter(row => row.changes.length).length;
    function change(field: string, mode: string, value: string) {
        setDraft({ ...draft, [field]: { mode, value } });
        setReview(undefined);
        setError("");
        setMerge(false);
    }

    async function preview() {
        setBusy(true);
        setError("");
        setReview(undefined);
        setMerge(false);
        try {
            const batch = { selection, sourceFolder, operationId: v4(), edits: editsFor(draft) };
            const response = await agent.Photos.preview(batch);
            setReview({ result: response, batch });
        } catch (e) {
            setError(e instanceof Error && !("response" in e) ? e.message :
                "Preview failed. Check the fields and refresh if the selection changed.");
        } finally { setBusy(false); }
    }

    async function apply() {
        if (!review) return;
        const batch = retry ?? { ...review.batch, preview: review.result.preview, confirm: true, merge };
        setBusy(true);
        setError("");
        try {
            const response = await agent.Photos.apply(batch);
            setSaved(response.archives.length);
        } catch (e) {
            const status = (e as { response?: { status: number } })?.response?.status;
            if (status === 409 || status === 400) {
                setReview(undefined);
                setRetry(undefined);
                setError("Request rejected. Refresh and review the current versions.");
            } else {
                setRetry(batch);
                setError("Outcome unknown. Retry this exact operation before changing the selection.");
            }
        } finally { setBusy(false); }
    }

    if (saved !== undefined) return <div role="status" className="ui positive message">
        Saved {saved} new versions. Run relocate-photos for pending placements. <button onClick={done}>Refresh photos</button>
    </div>;

    return <section className="ui segment" aria-label="Bulk editor">
        <h3>{sourceFolder ? "Edit " + sourceFolder : "Edit selected photos"}</h3>
        <p>Only specified fields change. Replacing a capture date removes its time and UTC offset. Physical files stay in place.</p>
        <fieldset disabled={busy || !!retry} style={{ border: 0, padding: 0 }}>
            {Object.entries(labels).filter(([field]) => !sourceFolder || field === "desiredSubfolder").map(([field, label]) => {
                const { mode, value } = draft[field] ?? { mode: "", value: "" };
                return <div key={field} style={{ display: "flex", flexWrap: "wrap", gap: 8, marginBottom: 8 }}>
                    <label style={{ minWidth: 140 }} htmlFor={"edit-" + field}>{label}</label>
                    <select id={"edit-" + field} value={mode} onChange={e => change(field, e.target.value, value)}>
                        <option value="">Unchanged</option>
                        <option value="set">{sourceFolder ? "Rename" : "Replace"}</option>
                        {!sourceFolder && <option value="fill">Fill missing</option>}
                        {["description", "dateTakenEvidence"].includes(field) && <option value="append">Append</option>}
                        <option value="clear">Clear</option>
                    </select>
                    {mode && mode !== "clear" && <input aria-label={label + " value"} value={value}
                        style={{ flex: 1 }} placeholder={field === "captureDate" ? "YYYY, YYYY-MM, YYYY-MM-DD or YYYY-MM-DD..YYYY-MM-DD" : label}
                        onChange={e => change(field, mode, e.target.value)} />}
                </div>;
            })}
            <button className="ui button" disabled={!Object.values(draft).some(e => e.mode)} onClick={preview}>Preview changes</button>
        </fieldset>
        {error && <p role="alert">{error}</p>}
        {retry && <p>Operation ID <code>{review?.batch.operationId}</code></p>}
        {result && <>
            <h4>{changed} of {result.rows.length} changing · {result.rows.filter(r => r.pending).length} pending after save</h4>
            <div style={{ maxHeight: 320, overflow: "auto", overflowWrap: "anywhere" }}>
                {result.rows.map(row => <div key={row.id} className="ui segment">
                    <strong>{row.path}</strong> {row.pending && " → " + row.destination}
                    {!row.changes.length && " · Unchanged"}
                    {row.changes.map(c => <div key={c.field} style={{ whiteSpace: "pre-wrap" }}>
                        {c.field} · {c.before ?? "Empty"} → {c.after ?? "Empty"}
                    </div>)}
                </div>)}
            </div>
            {result.mergeCount > 0 && <p><label><input type="checkbox" disabled={busy || !!retry}
                checked={merge} onChange={e => setMerge(e.target.checked)} /> Merge with {result.mergeCount} existing photos</label></p>}
            <button className="ui primary button" onClick={apply} disabled={!changed || busy || (result.mergeCount > 0 && !merge)}>
                {retry ? "Retry same operation" : "Confirm and save"}
            </button>
        </>}
    </section>;
}
