export interface PersonSummary {
    id: string;
    archiveId: string | null;
    firstName: string | null;
    surname: string | null;
    validFrom?: string | null;
    validTo?: string | null;
}

export interface Person extends PersonSummary {
    nickname: string | null;
    gender: "Male" | "Female" | "Other" | null;
    category: string | null;
    description: string | null;
    streetAddress: string | null;
    postalCode: string | null;
    city: string | null;
    country: string | null;
    phoneNumber: string | null;
    emailAddress: string | null;
    latestPossibleBirthDate: string | null;
    earliestPossibleDeathDate: string | null;
    validFrom: string | null;
    validTo: string | null;
}

export interface PersonVersion extends Person {
    archiveId: string;
    validFrom: string;
    validTo: string;
}

export type PersonVersionUpdate = Omit<Person, "id" | "archiveId" | "validTo" | "validFrom" |
    "latestPossibleBirthDate" | "earliestPossibleDeathDate"> & {
    expectedArchiveId: string;
    validFrom: string;
};

export type PersonProfile = Omit<Person, "id" | "archiveId" | "validFrom" | "validTo">;

export type CreatePersonRequest = PersonProfile & { validFrom?: string; validTo?: string };

export type PersonCorrection = PersonProfile & {
    validFrom: string;
    validTo: string;
    sourceArchiveId?: string;
    expectedArchiveIds: string[];
};

export interface RelationProfile {
    description: string;
    validFrom: string | null;
    validTo: string | null;
}

export interface PersonRelation extends RelationProfile {
    id: string;
    archiveId: string;
    subjectPersonId: string;
    objectPersonId: string;
    subjectName: string | null;
    objectName: string | null;
}

export function personName(person: PersonSummary) {
    return `${person.firstName ?? ""} ${person.surname ?? ""}`.trim() || "Unnamed person";
}
