export interface TermContent {
    name: string;
    description: string | null;
}

export interface Term extends TermContent {
    id: string;
    archiveId: string;
    createdAt: string;
    recordedAt: string;
}
