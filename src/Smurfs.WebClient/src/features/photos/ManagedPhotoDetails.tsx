import React, { useEffect, useState } from "react";
import { Button, Header, Label, Loader, Message } from "semantic-ui-react";
import agent from "../../app/api/agent";
import { Photo, PhotoAsset, PhotoImportSource } from "../../app/models/photo";

function useAssetData<T>(id: string, load: (id: string) => Promise<T>) {
    const [data, setData] = useState<T>();
    const [failed, setFailed] = useState(false);
    const [attempt, setAttempt] = useState(0);

    useEffect(() => {
        let active = true;
        setFailed(false);
        setData(undefined);
        load(id).then(value => {
            if (active) setData(value);
        }).catch(() => {
            if (active) setFailed(true);
        });
        return () => { active = false; };
    }, [id, load, attempt]);

    return { data, failed, retry: () => setAttempt(value => value + 1) };
}

function metadataText(raw: string) {
    try {
        return JSON.stringify(JSON.parse(raw), null, 2);
    } catch {
        return raw;
    }
}

function Provenance({ sources }: { sources: PhotoImportSource[] }) {
    if (!sources.length) return <p>No import occurrences recorded.</p>;
    const collections = new Set(sources.map(source => source.sourceId)).size;
    return <>
        <p>{sources.length} {sources.length === 1 ? "occurrence" : "occurrences"} of this original in{" "}
            {collections} source {collections === 1 ? "collection" : "collections"}.</p>
        <ol className="photo-occurrences">
            {sources.map(source => <li key={source.id}>
                <strong>{source.originalFileName}</strong>
                <dl className="photo-properties">
                    <dt>Original path</dt><dd>{source.originalRelativePath}</dd>
                    <dt>Source collection</dt>
                    <dd>{source.sourceName
                        ? <><strong>{source.sourceName}</strong>
                            <details><summary>Collection ID</summary><code>{source.sourceId}</code></details></>
                        : <code>{source.sourceId}</code>}
                    </dd>
                    <dt>Imported</dt><dd><time dateTime={source.importedAt}>{source.importedAt}</time></dd>
                </dl>
                {source.extractedMetadata
                    ? <details><summary>Extracted metadata</summary><pre>{metadataText(source.extractedMetadata)}</pre></details>
                    : <span>No extracted metadata.</span>}
            </li>)}
        </ol>
    </>;
}

function Original({ asset }: { asset: PhotoAsset }) {
    return <dl className="photo-properties">
        <dt>File type</dt><dd>{asset.fileType}</dd>
        <dt>Dimensions</dt><dd>{asset.width && asset.height ? asset.width + " × " + asset.height + " px" : "Unknown"}</dd>
        <dt>File size</dt><dd>{asset.fileSize.toLocaleString()} bytes</dd>
        <dt>SHA-256</dt><dd><code>{asset.fileHash}</code></dd>
    </dl>;
}

export default function ManagedPhotoDetails({ assetId, photo, historical }: {
    assetId: string; photo: Photo; historical: boolean;
}) {
    const asset = useAssetData(assetId, agent.Photos.asset);
    const sources = useAssetData(assetId, agent.Photos.sources);
    // Camera dates are local wall times. Browser time zones must not move January 1 into the prior year.
    const year = photo.confirmedCaptureYear === undefined
        ? photo.dateTaken?.slice(0, 4)
        : photo.confirmedCaptureYear?.toString().padStart(4, "0");
    const location = asset.data?.relativePath ?? photo.managedRelativePath;
    const parts = location?.replace(/\\/g, "/").split("/");
    const folder = photo.desiredSubfolder !== undefined ? (photo.desiredSubfolder ? "/" + photo.desiredSubfolder : "")
        : parts?.length === 4 && parts[0].toLowerCase() === "originals" ? "/" + parts[2] : "";
    const expected = photo.expectedFolder ?? "Originals/" + (year || "UnknownYear") + folder;
    const directory = parts?.slice(0, -1).join("/");
    const matches = directory?.toLowerCase() === expected.toLowerCase();

    return <section className="photo-managed" aria-label="Repository details">
        <Header as="h2">Managed original</Header>
        {historical && <p>The managed location and import provenance are current. The photo fields below reflect the selected snapshot.</p>}
        <dl className="photo-properties">
            <dt>Photo asset ID</dt><dd><code>{assetId}</code></dd>
            <dt>Recorded path</dt><dd>{photo.filePath}</dd>
            <dt>Descriptive folder</dt><dd>{photo.desiredSubfolder ?? (folder.slice(1) || "Year folder only")}</dd>
            <dt>Current managed path</dt><dd>{location || "Unavailable"}</dd>
            <dt>{historical ? "Folder for snapshot date" : "Expected folder"}</dt><dd>{expected}</dd>
            {!historical && location && <>
                <dt>Placement</dt><dd><Label color={matches ? "teal" : "orange"}>
                    {matches ? "Current" : "Relocation pending"}
                </Label></dd>
            </>}
        </dl>
        <p className="photo-catalog-note">Catalog information only. Use <code>check-photos</code> to verify files on disk.</p>
        {asset.failed
            ? <Message warning>Unable to load original details. <Button size="small" onClick={asset.retry}>Retry original</Button></Message>
            : asset.data ? <Original asset={asset.data} /> : <Loader active inline size="small">Loading original</Loader>}
        <Header as="h2" dividing>Import provenance</Header>
        {sources.failed
            ? <Message warning>Unable to load import provenance. <Button size="small" onClick={sources.retry}>Retry provenance</Button></Message>
            : sources.data ? <Provenance sources={sources.data} /> : <Loader active inline size="small">Loading provenance</Loader>}
    </section>;
}
