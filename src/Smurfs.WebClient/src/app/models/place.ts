export interface PlaceContent {
    name: string;
    latitude: number | null;
    longitude: number | null;
}

export interface Place extends PlaceContent {
    id: string;
    archiveId: string;
    createdAt: string;
    recordedAt: string;
}
