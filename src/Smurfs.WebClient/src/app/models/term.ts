export interface TermContent {
    name: string;
    description: string | null;
    category: string | null;
    source: string | null;
}

export interface Term extends TermContent {
    id: string;
    archiveId: string;
    createdAt: string;
    recordedAt: string;
}

export interface TermRelation {
    id: string;
    archiveId: string;
    subjectTermId: string;
    objectTermId: string;
    subjectName: string;
    objectName: string;
    description: string;
}
