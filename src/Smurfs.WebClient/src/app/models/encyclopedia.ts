export type DataScope = "People" | "Glossary" | "Places" | "Photos" | "Entire";

export interface NativeImportReport {
    legacyEntire?: boolean;
    missingPhotos?: boolean;
    missingPhotoAssets?: boolean;
    dryRun: boolean;
    received: {
        people: number;
        personVersions: number;
        personRelations: number;
        personRelationVersions: number;
        terms: number;
        termVersions: number;
        termRelations: number;
        termRelationVersions: number;
        places: number;
        placeVersions: number;
        photos: number;
        photoVersions: number;
        photoAssets: number;
        photoImportSources: number;
    };
    restored: boolean;
    targetNotEmpty: boolean;
    issues: { collection: string; row: number | null; message: string }[];
}

export interface NativeImportProblem {
    title?: string;
    errors?: Record<string, string[]>;
}

export interface DataCheckReport {
    people: number;
    personVersions: number;
    relations: number;
    relationVersions: number;
    terms: number;
    termVersions: number;
    termRelations: number;
    termRelationVersions: number;
    places: number;
    placeVersions: number;
    photos: number;
    photoVersions: number;
    findings: DataCheckFinding[];
}

export interface DataCheckFinding {
    rule: string;
    recordName: string;
    message: string;
    photoId?: string | null;
    placeId?: string | null;
    termId?: string | null;
    personId: string | null;
    relationId: string | null;
    profileOn: string | null;
    intervals: { archiveId: string; validFrom: string | null; validTo: string | null }[];
}
