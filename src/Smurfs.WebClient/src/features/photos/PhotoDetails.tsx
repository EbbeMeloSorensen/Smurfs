import React, { useEffect, useState } from "react";
import { Link, Redirect, useHistory, useLocation, useParams } from "react-router-dom";
import { Button, Form, Header, Loader, Message, Segment } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { Photo } from "../../app/models/photo";
import CaptureFields from "./CaptureFields";
import { captureText } from "./captureDate";
import ManagedPhotoDetails from "./ManagedPhotoDetails";
import { Draft, draftFrom, groups, parseDraft, proposedFolder } from "./photoFields";

export default function PhotoDetails() {
    const { id } = useParams<{ id?: string }>();
    const { search } = useLocation();
    const knownAt = new URLSearchParams(search).get("knownAt") || undefined;
    if (!id && knownAt) return <Redirect to={{ pathname: "/photos", search }} />;
    return <PhotoPage key={id + search} id={id} search={search} knownAt={knownAt} />;
}

function PhotoPage({ id, search, knownAt }: { id?: string; search: string; knownAt?: string }) {
    const history = useHistory();
    const { state } = useLocation<{ map?: object }>();
    const list = state?.map ? { pathname: "/map", state: state.map } : { pathname: "/photos", search };
    const [photo, setPhoto] = useState<Photo>();
    const [editing, setEditing] = useState(!id);
    const [draft, setDraft] = useState<Draft>({});
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState("");
    const [conflict, setConflict] = useState(false);
    const [attempt, setAttempt] = useState(0);

    useEffect(() => {
        if (!id) return;
        let active = true;
        agent.Photos.details(id, knownAt).then(result => {
            if (active) setPhoto(result);
        }).catch(() => {
            if (active) setError("Unable to load this photo.");
        });
        return () => { active = false; };
    }, [id, knownAt, attempt]);

    function reload() {
        setError("");
        setPhoto(undefined);
        setConflict(false);
        setEditing(false);
        setAttempt(previous => previous + 1);
    }

    const { content, errors, valid } = parseDraft(draft, photo);
    const cannotSave = busy || !!knownAt || !valid || conflict;

    async function save() {
        if (cannotSave) return;
        setBusy(true);
        setError("");
        try {
            if (photo) {
                await agent.Photos.update(photo.id, { ...content, expectedArchiveId: photo.archiveId });
                reload();
            } else {
                await agent.Photos.create(content);
            }
        } catch (reason: any) {
            if (reason?.response?.status === 409) {
                setConflict(true);
                setError("This photo has changed. Copy any edits you want to keep before reloading.");
            } else {
                setError("Unable to save this photo. Please try again.");
            }
            return;
        } finally {
            setBusy(false);
        }

        if (!photo) history.push(list);
    }

    async function deletePhoto() {
        if (!photo || knownAt || busy || !window.confirm(`Delete ${photo.filePath} from Photos? The image file will be kept.`)) return;
        setBusy(true);
        setError("");
        try {
            await agent.Photos.delete(photo.id);
            history.replace(list);
        } catch {
            setError("Unable to delete this photo. Please try again.");
            setBusy(false);
        }
    }

    return (
        <Segment.Group style={{ overflowWrap: "anywhere" }}>
            <Segment>
                <Header as="h1">{editing ? (id ? "Edit photo" : "Create photo") : photo?.filePath ?? "Photo details"}</Header>
                <Link to={list}>Back to {state?.map ? "Map" : "Photos"}</Link>
                {knownAt && <Message info content={`Historical snapshot. Known at ${new Date(knownAt).toLocaleString()}. Read-only.`} />}
            </Segment>
            <Segment>
                {error && <Message negative>
                    <p>{error}</p>
                    {(conflict || (id && !photo)) && <Button onClick={reload}>{conflict ? "Reload photo" : "Retry"}</Button>}
                </Message>}
                {editing ? (
                    <Form className="person-profile-form" onSubmit={save}>
                        {photo?.photoAssetId && <Message visible info content="The recorded path, byte size and SHA-256 are read-only. Use the API Console to relocate a managed original." />}
                        {photo?.photoAssetId && <Form.Field error={!!errors.desiredSubfolder}>
                            <label htmlFor="photo-folder">Descriptive folder</label>
                            <div>
                                <input id="photo-folder" value={draft.desiredSubfolder ?? ""} disabled={busy}
                                    aria-invalid={!!errors.desiredSubfolder} aria-describedby="photo-folder-help"
                                    placeholder="Holiday in Italy" onChange={event => setDraft({ ...draft, desiredSubfolder: event.target.value })} />
                                <p id="photo-folder-help">Leave blank to use the year folder alone. Saving changes the catalog only.</p>
                                {errors.desiredSubfolder && <p role="alert">{errors.desiredSubfolder}</p>}
                                <p>Current managed path <code>{photo.managedRelativePath || "Unavailable"}</code></p>
                                {!Object.keys(errors).length && <p>Proposed folder <code>{proposedFolder(content)}</code></p>}
                                <Button type="button" size="small" disabled={busy || !draft.desiredSubfolder}
                                    onClick={() => setDraft({ ...draft, desiredSubfolder: "" })}>Clear folder</Button>
                            </div>
                        </Form.Field>}
                        {groups.map(group => <React.Fragment key={group.heading}>
                            <Header as="h3" dividing>{group.heading}</Header>
                            {group.heading === "Capture" && <CaptureFields draft={draft} errors={errors} busy={busy} setDraft={setDraft} />}
                            {group.fields.map(({ key, label, hint, range }) => {
                                if (key === "dateTaken" && draft.mode !== "Timestamp") return null;
                                const props = {
                                    id: "photo-" + key, value: draft[key] ?? "", disabled: busy,
                                    readOnly: !!photo?.photoAssetId && ["filePath", "fileHash", "fileSize"].includes(key),
                                    "aria-invalid": !!errors[key],
                                    onChange: (event: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) =>
                                        setDraft({ ...draft, [key]: event.target.value })
                                };
                                return <Form.Field key={key} required={key === "filePath"} error={!!errors[key]}>
                                    <label htmlFor={props.id}>{label}</label>
                                    <div>
                                        {key === "description" || key === "source" || key === "dateTakenEvidence"
                                            ? <textarea {...props} placeholder={hint} rows={key === "description" ? 4 : 2} />
                                            : <input {...props} required={key === "filePath"} placeholder={hint}
                                                inputMode={range ? "decimal" : "text"} />}
                                        {errors[key] && <p role="alert">{errors[key]}</p>}
                                    </div>
                                </Form.Field>;
                            })}
                        </React.Fragment>)}
                        <Button primary type="submit" disabled={cannotSave} loading={busy}>
                            {id ? "Save changes" : "Create photo"}
                        </Button>
                        <Button type="button" disabled={busy} onClick={() => {
                            if (!id) history.replace(list);
                            else if (conflict) reload();
                            else { setEditing(false); setError(""); }
                        }}>Cancel</Button>
                    </Form>
                ) : photo ? (
                    <>
                        {photo.photoAssetId
                            ? <ManagedPhotoDetails assetId={photo.photoAssetId} photo={photo} historical={!!knownAt} />
                            : <p className="photo-legacy">Legacy registration · No managed original is linked.</p>}
                        {groups.map(group => {
                            const populated = group.fields.filter(({ key }) => key !== "filePath" && (key === "dateTaken" || photo[key] != null));
                            if (!populated.length) return null;
                            return <React.Fragment key={group.heading}>
                                <Header as="h3" dividing>{group.heading}</Header>
                                <dl className="photo-properties">
                                    {populated.map(({ key, label }) => <React.Fragment key={key}>
                                        <dt>{label}</dt>
                                        <dd>{key === "dateTaken" ? captureText(photo) : photo[key]}</dd>
                                    </React.Fragment>)}
                                </dl>
                            </React.Fragment>;
                        })}
                        {!knownAt && <div className="person-actions">
                            <Button primary disabled={busy} onClick={() => {
                                setError("");
                                setDraft(draftFrom(photo));
                                setEditing(true);
                            }}>Edit photo</Button>
                            <Button negative disabled={busy} loading={busy} onClick={deletePhoto}>Delete photo</Button>
                        </div>}
                    </>
                ) : !error && <Loader active inline="centered">Loading photo</Loader>}
            </Segment>
        </Segment.Group>
    );
}
