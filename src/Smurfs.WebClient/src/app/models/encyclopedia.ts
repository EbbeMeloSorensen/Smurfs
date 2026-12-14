export interface NativeImportReport {
    dryRun: boolean;
    received: {
        people: number;
        personVersions: number;
        personRelations: number;
        personRelationVersions: number;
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
    findings: DataCheckFinding[];
}

export interface DataCheckFinding {
    rule: string;
    recordName: string;
    message: string;
    personId: string | null;
    relationId: string | null;
    profileOn: string | null;
    intervals: { archiveId: string; validFrom: string | null; validTo: string | null }[];
}
