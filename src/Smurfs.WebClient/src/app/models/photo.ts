export interface CaptureDate {
    precision: "Year" | "Month" | "Day" | "Range";
    earliestDate: string | null;
    latestDate: string | null;
    nominalYear: number | null;
    nominalMonth: number | null;
    nominalDay: number | null;
}

export interface PhotoContent {
    desiredSubfolder?: string | null;
    captureDate?: CaptureDate | null;
    dateTakenEvidence?: string | null;
    filePath: string;
    title: string | null;
    description: string | null;
    category: string | null;
    source: string | null;
    photographer: string | null;
    copyright: string | null;
    dateTaken: string | null;
    utcOffset: string | null;
    latitude: number | null;
    longitude: number | null;
    altitude: number | null;
    width: number | null;
    height: number | null;
    orientation: number | null;
    fileSize: number | null;
    fileType: string | null;
    cameraMake: string | null;
    cameraModel: string | null;
    fileHash: string | null;
}

export interface Photo extends PhotoContent {
    expectedFolder?: string | null;
    differsFromExpectedFolder?: boolean;
    id: string;
    createdAt: string;
    archiveId: string;
    photoAssetId?: string | null;
    managedRelativePath?: string | null;
    confirmedCaptureYear?: number | null;
    recordedAt: string;
}

export interface PhotoAsset {
    id: string;
    createdAt: string;
    relativePath: string;
    fileHash: string;
    fileSize: number;
    fileType: string;
    width: number | null;
    height: number | null;
    orientation: number | null;
    cameraMake: string | null;
    cameraModel: string | null;
}

export interface PhotoImportSource {
    id: string;
    photoAssetId: string;
    sourceId: string;
    sourceName?: string | null;
    originalFileName: string;
    originalRelativePath: string;
    importedAt: string;
    extractedMetadata: string | null;
}

export interface PhotoReview {
    preview: string;
    mergeCount: number;
    rows: {
        id: string;
        path: string;
        pending: boolean;
        destination?: string;
        changes: { field: string; before?: string; after?: string }[];
    }[];
}

export interface PhotoFolder {
    path: string;
    members: { id: string; archiveId: string; filePath: string; pending?: boolean }[];
}
