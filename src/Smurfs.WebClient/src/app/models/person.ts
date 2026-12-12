export interface PersonSummary {
    id: string;
    archiveId: string | null;
    firstName: string | null;
    surname: string | null;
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

export type PersonCorrection = Omit<PersonVersion, "id" | "archiveId"> & {
    sourceArchiveId?: string;
    expectedArchiveIds: string[];
};

export function personName(person: PersonSummary) {
    return `${person.firstName ?? ""} ${person.surname ?? ""}`.trim() || "Unnamed person";
}
