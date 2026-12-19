export interface PhotoContent {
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
    id: string;
    createdAt: string;
    archiveId: string;
    recordedAt: string;
}
