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
