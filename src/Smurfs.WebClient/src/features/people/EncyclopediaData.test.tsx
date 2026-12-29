import React from "react";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import agent from "../../app/api/agent";
import { NativeImportReport } from "../../app/models/encyclopedia";
import EncyclopediaData from "./EncyclopediaData";

jest.mock("../../app/api/agent", () => ({
    __esModule: true,
    default: { Encyclopedia: { exportJson: jest.fn(), importJson: jest.fn(), check: jest.fn(), clear: jest.fn() } }
}));

const importJson = agent.Encyclopedia.importJson as jest.MockedFunction<typeof agent.Encyclopedia.importJson>;
const preview: NativeImportReport = {
    dryRun: true,
    received: { people: 2, personVersions: 4, personRelations: 1, personRelationVersions: 3, terms: 0, termVersions: 0, termRelations: 0, termRelationVersions: 0, places: 0, placeVersions: 0, photos: 0, photoVersions: 0, photoAssets: 0, photoImportSources: 0 },
    restored: false,
    targetNotEmpty: false,
    issues: []
};

beforeEach(() => {
    importJson.mockReset();
});

function chooseFile(name: string) {
    const file = new File(["{}"], name, { type: "application/json" });
    fireEvent.change(screen.getByLabelText("Import JSON"), { target: { files: [file] } });
    return file;
}

test("validates the selected file and previews counts before allowing a restore", async () => {
    importJson.mockResolvedValueOnce(preview).mockResolvedValueOnce(preview)
        .mockResolvedValueOnce({ ...preview, dryRun: false, restored: true });
    render(<MemoryRouter initialEntries={["/data-tools"]}><EncyclopediaData /></MemoryRouter>);

    expect(screen.getByLabelText("Scope")).toHaveValue("People");
    const validate = screen.getByRole("button", { name: "Validate file" });
    const restore = screen.getByRole("button", { name: "Restore People" });
    expect(validate).toBeDisabled();
    const first = chooseFile("first.json");
    expect(restore).toBeDisabled();
    expect(importJson).not.toHaveBeenCalled();

    fireEvent.click(validate);
    expect(await screen.findByText("Validation passed. The file is ready to restore.")).toBeInTheDocument();
    expect(importJson).toHaveBeenLastCalledWith(first, true, "People");
    expect(within(screen.getByRole("row", { name: "People 2" })).getByRole("cell", { name: "2" })).toBeVisible();
    expect(screen.getByRole("row", { name: "Person versions 4" })).toBeVisible();
    expect(screen.getByRole("row", { name: "Person relations 1" })).toBeVisible();
    expect(screen.getByRole("row", { name: "Person relation versions 3" })).toBeVisible();
    expect(screen.queryByText("Term relations")).toBeNull();
    expect(restore).toBeEnabled();

    const second = chooseFile("second.json");
    expect(restore).toBeDisabled();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    fireEvent.click(validate);
    expect(await screen.findByText("Validation passed. The file is ready to restore.")).toBeInTheDocument();
    expect(importJson).toHaveBeenLastCalledWith(second, true, "People");

    fireEvent.click(restore);
    expect(await screen.findByText("People restored.")).toBeInTheDocument();
    expect(importJson).toHaveBeenLastCalledWith(second, false, "People");
    expect(restore).toBeDisabled();
});

test("shows row issues, malformed JSON errors, and a restore conflict", async () => {
    importJson.mockResolvedValueOnce({
        ...preview, issues: [{ collection: "personRelations", row: 2, message: "Duplicate ID." }]
    }).mockResolvedValueOnce({ errors: { "$.people": ["An array is required."] } })
        .mockResolvedValueOnce(preview).mockResolvedValueOnce({ ...preview, dryRun: false, targetNotEmpty: true });
    render(<MemoryRouter><EncyclopediaData /></MemoryRouter>);
    chooseFile("snapshot.json");
    const validate = screen.getByRole("button", { name: "Validate file" });
    const restore = screen.getByRole("button", { name: "Restore People" });

    fireEvent.click(validate);
    expect(await screen.findByText("Person relations, row 2: Duplicate ID.")).toBeVisible();
    expect(screen.getByRole("row", { name: "People 2" })).toBeVisible();
    expect(restore).toBeDisabled();

    fireEvent.click(validate);
    expect(await screen.findByText("$.people: An array is required.")).toBeVisible();
    expect(restore).toBeDisabled();

    fireEvent.click(validate);
    await screen.findByText("Validation passed. The file is ready to restore.");
    fireEvent.click(restore);
    expect(await screen.findByText("People must be empty before you can restore this file.")).toBeVisible();
    expect(restore).toBeDisabled();
});

test("downloads the native JSON with the export filename", async () => {
    await verifyDownload("People", "people.json");
});

test("downloads the entire Encyclopedia as encyclopedia.json", async () => {
    await verifyDownload("Entire", "encyclopedia.json");
});

async function verifyDownload(scope: string, filename: string) {
    const blob = new Blob(["{}"], { type: "application/json" });
    const exportJson = agent.Encyclopedia.exportJson as jest.MockedFunction<typeof agent.Encyclopedia.exportJson>;
    exportJson.mockResolvedValueOnce(blob);
    const createUrl = Object.getOwnPropertyDescriptor(URL, "createObjectURL");
    const revokeUrl = Object.getOwnPropertyDescriptor(URL, "revokeObjectURL");
    const create = jest.fn().mockReturnValue("blob:encyclopedia");
    const revoke = jest.fn();
    Object.defineProperty(URL, "createObjectURL", { configurable: true, value: create });
    Object.defineProperty(URL, "revokeObjectURL", { configurable: true, value: revoke });
    const click = jest.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (this: HTMLAnchorElement) {
        expect(this.download).toBe(filename);
        expect(this.href).toBe("blob:encyclopedia");
    });

    try {
        render(<MemoryRouter><EncyclopediaData /></MemoryRouter>);
        fireEvent.change(screen.getByLabelText("Scope"), { target: { value: scope } });
        fireEvent.click(screen.getByRole("button", { name: "Export JSON" }));
        await screen.findByRole("button", { name: "Export JSON" });
        await new Promise(resolve => setTimeout(resolve, 1100));
        expect(create).toHaveBeenCalledWith(blob);
        expect(click).toHaveBeenCalledTimes(1);
        expect(revoke).toHaveBeenCalledWith("blob:encyclopedia");
        expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    } finally {
        click.mockRestore();
        if (createUrl) Object.defineProperty(URL, "createObjectURL", createUrl);
        else Reflect.deleteProperty(URL, "createObjectURL");
        if (revokeUrl) Object.defineProperty(URL, "revokeObjectURL", revokeUrl);
        else Reflect.deleteProperty(URL, "revokeObjectURL");
    }
}

test.each(["Glossary", "Entire"])("checks current term relations in %s", async scope => {
    const check = agent.Encyclopedia.check as jest.MockedFunction<typeof agent.Encyclopedia.check>;
    check.mockResolvedValueOnce({
        people: 0, personVersions: 0, relations: 0, relationVersions: 0, terms: 3, termVersions: 3,
        termRelations: 2, termRelationVersions: 1, places: 0, placeVersions: 0, photos: 0, photoVersions: 0,
        findings: [{
            rule: "termRelation.inactive-participant", recordName: "contains", message: "A related term is missing.",
            personId: null, relationId: "relation", profileOn: null, termId: "atlas",
            intervals: [{ archiveId: "version", validFrom: null, validTo: null }]
        }]
    });
    render(<MemoryRouter><EncyclopediaData /></MemoryRouter>);
    fireEvent.change(screen.getByLabelText("Scope"), { target: { value: scope } });
    fireEvent.click(screen.getByText("Check data"));
    expect(await screen.findByText(/2 term relations and 1 term relation version\./)).toBeVisible();
    expect(check).toHaveBeenCalledWith(scope);
    expect(screen.getByRole("link", { name: "contains" })).toHaveAttribute("href", "/glossary/atlas");
    expect(screen.getByText("Relation ID relation")).toBeVisible();
    expect(screen.getByText("Version ID version")).toBeVisible();
    expect(screen.queryByText("Unknown to Unknown")).toBeNull();
});

test("reports dataset violations with links to the affected records", async () => {
    const check = agent.Encyclopedia.check as jest.MockedFunction<typeof agent.Encyclopedia.check>;
    check.mockResolvedValueOnce({
        people: 1, personVersions: 2, relations: 1, relationVersions: 1, terms: 0, termVersions: 0, termRelations: 0, termRelationVersions: 0, places: 0, placeVersions: 0, photos: 0, photoVersions: 0,
        findings: [
            {
                rule: "person.birth-bound", recordName: "Ada Lovelace", message: "Birth bound is outside the first interval.",
                personId: "ada", relationId: null, profileOn: null,
                intervals: [{ archiveId: "first", validFrom: "1815-12-10", validTo: "1840-01-01" }]
            },
            {
                rule: "relation.inactive-participant", recordName: "knows", message: "A participant is inactive.",
                personId: "ada", relationId: "relation-id", profileOn: "1840-01-01", intervals: []
            }
        ]
    });
    render(<MemoryRouter><EncyclopediaData /></MemoryRouter>);
    expect(check).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Check data" }));
    expect(await screen.findByText("2 violations")).toBeInTheDocument();
    expect(screen.getByText("1815-12-10 to 1840-01-01")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Ada Lovelace" })).toHaveAttribute("href", "/people/ada/lifeline");
    expect(screen.getByRole("link", { name: "knows" })).toHaveAttribute("href", "/people/ada?profileOn=1840-01-01");
});

test("requires typed confirmation and revalidates the same file after clearing", async () => {
    const clear = agent.Encyclopedia.clear as jest.MockedFunction<typeof agent.Encyclopedia.clear>;
    clear.mockResolvedValueOnce(undefined);
    importJson.mockResolvedValueOnce(preview).mockResolvedValueOnce(preview)
        .mockResolvedValueOnce({ ...preview, dryRun: false, restored: true });
    render(<MemoryRouter><EncyclopediaData /></MemoryRouter>);

    const file = chooseFile("snapshot.json");
    const validate = screen.getByRole("button", { name: "Validate file" });
    const restore = screen.getByRole("button", { name: "Restore People" });
    fireEvent.click(validate);
    await screen.findByText("Validation passed. The file is ready to restore.");
    expect(restore).toBeEnabled();

    fireEvent.click(screen.getByRole("button", { name: "Clear People" }));
    const confirmation = screen.getByLabelText("Type CLEAR PEOPLE to confirm");
    const confirm = screen.getByRole("button", { name: "Confirm clear" });
    expect(confirm).toBeDisabled();
    fireEvent.change(confirmation, { target: { value: "clear" } });
    expect(confirm).toBeDisabled();
    expect(clear).not.toHaveBeenCalled();
    fireEvent.change(confirmation, { target: { value: "CLEAR PEOPLE" } });
    fireEvent.click(confirm);

    const cleared = await screen.findByText("People cleared. Validate the selected file again before restoring.");
    expect(cleared).toBeVisible();
    fireEvent.click(screen.getByRole("button", { name: "Dismiss success message" }));
    expect(cleared).not.toBeInTheDocument();
    expect(clear).toHaveBeenCalledTimes(1);
    expect(clear).toHaveBeenCalledWith("People");
    expect(restore).toBeDisabled();
    expect(validate).toBeEnabled();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();

    fireEvent.click(validate);
    await screen.findByText("Validation passed. The file is ready to restore.");
    expect(importJson).toHaveBeenLastCalledWith(file, true, "People");
    expect(restore).toBeEnabled();
    fireEvent.click(restore);
    expect(await screen.findByText("People restored.")).toBeVisible();
    expect(importJson).toHaveBeenLastCalledWith(file, false, "People");
});

test("shows glossary relation counts during validation and after restore", async () => {
    const received = { ...preview.received, terms: 3, termVersions: 5, termRelations: 2, termRelationVersions: 4 };
    importJson.mockResolvedValueOnce({ ...preview, received })
        .mockResolvedValueOnce({ ...preview, received, dryRun: false, restored: true });
    render(<MemoryRouter><EncyclopediaData /></MemoryRouter>);
    fireEvent.change(screen.getByLabelText("Scope"), { target: { value: "Glossary" } });
    const file = chooseFile("glossary.json");
    fireEvent.click(screen.getByText("Validate file"));
    expect(await screen.findByRole("row", { name: "Term relations 2" })).toBeVisible();
    expect(screen.getByRole("row", { name: "Term relation versions 4" })).toBeVisible();
    expect(screen.queryByText("Person relations")).toBeNull();
    expect(importJson).toHaveBeenLastCalledWith(file, true, "Glossary");

    fireEvent.click(screen.getByText("Restore Glossary"));
    expect(await screen.findByText("Glossary restored.")).toBeVisible();
    expect(importJson).toHaveBeenLastCalledWith(file, false, "Glossary");
    expect(screen.getByRole("row", { name: "Term relations 2" })).toBeVisible();
    expect(screen.getByRole("row", { name: "Term relation versions 4" })).toBeVisible();
});

test("resets validation and confirmation when switching data scope", async () => {
    importJson.mockResolvedValue({ ...preview, received: { ...preview.received, terms: 1, termVersions: 2, termRelations: 7, termRelationVersions: 8, places: 3, placeVersions: 4, photos: 5, photoVersions: 6 } });
    render(<MemoryRouter><EncyclopediaData /></MemoryRouter>);
    const file = chooseFile("snapshot.json");
    const scope = screen.getByLabelText("Scope");
    fireEvent.change(scope, { target: { value: "Glossary" } });
    fireEvent.click(screen.getByText("Validate file"));
    expect(await screen.findByRole("row", { name: "Terms 1" })).toBeVisible();
    expect(screen.queryByRole("row", { name: "People 2" })).toBeNull();
    expect(importJson).toHaveBeenLastCalledWith(file, true, "Glossary");
    expect(screen.getByText("Restore Glossary")).toBeEnabled();
    fireEvent.click(screen.getByRole("button", { name: "Clear Glossary" }));
    fireEvent.change(screen.getByLabelText("Type CLEAR GLOSSARY to confirm"), { target: { value: "CLEAR GLOSSARY" } });
    expect(screen.getByText("Confirm clear")).toBeEnabled();
    fireEvent.change(scope, { target: { value: "Entire" } });
    expect(screen.queryByText("Confirm clear")).toBeNull();
    expect(screen.getByText("Restore Entire Encyclopedia")).toBeDisabled();
    fireEvent.click(screen.getByText("Validate file"));
    expect(await screen.findByRole("row", { name: "Terms 1" })).toBeVisible();
    expect(screen.getByRole("row", { name: "People 2" })).toBeVisible();
    expect(screen.getByRole("row", { name: "Term relations 7" })).toBeVisible();
    expect(screen.getByRole("row", { name: "Term relation versions 8" })).toBeVisible();
    expect(screen.getByRole("row", { name: "Places 3" })).toBeVisible();
    expect(screen.getByRole("row", { name: "Photos 5" })).toBeVisible();
    expect(screen.getByRole("row", { name: "Photo versions 6" })).toBeVisible();
    expect(screen.getByRole("row", { name: "Place versions 4" })).toBeVisible();
    expect(importJson).toHaveBeenLastCalledWith(file, true, "Entire");
    fireEvent.click(screen.getByRole("button", { name: "Clear Entire Encyclopedia" }));
    fireEvent.change(screen.getByLabelText("Type CLEAR ENCYCLOPEDIA to confirm"), { target: { value: "CLEAR PEOPLE" } });
    expect(screen.getByText("Confirm clear")).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Type CLEAR ENCYCLOPEDIA to confirm"), { target: { value: "CLEAR ENCYCLOPEDIA" } });
    fireEvent.click(screen.getByText("Confirm clear"));
    await screen.findByText(/Entire Encyclopedia cleared/);
    expect(agent.Encyclopedia.clear).toHaveBeenLastCalledWith("Entire");
});

test("validates and restores Places separately and requires CLEAR PLACES", async () => {
    const report = { ...preview, received: { ...preview.received, places: 1, placeVersions: 2 } };
    importJson.mockResolvedValueOnce(report).mockResolvedValueOnce({ ...report, dryRun: false, restored: true });
    render(<MemoryRouter><EncyclopediaData /></MemoryRouter>);
    fireEvent.change(screen.getByLabelText("Scope"), { target: { value: "Places" } });
    const file = chooseFile("places.json");
    fireEvent.click(screen.getByText("Validate file"));
    expect(await screen.findByRole("row", { name: "Place versions 2" })).toBeVisible();
    expect(screen.queryByRole("row", { name: "Terms 0" })).toBeNull();
    expect(screen.queryByRole("row", { name: "People 2" })).toBeNull();
    expect(importJson).toHaveBeenCalledWith(file, true, "Places");
    fireEvent.click(screen.getByText("Restore Places"));
    await screen.findByText("Places restored.");
    expect(importJson).toHaveBeenCalledWith(file, false, "Places");
    fireEvent.click(screen.getByText("Clear Places"));
    const confirm = screen.getByLabelText("Type CLEAR PLACES to confirm");
    fireEvent.change(confirm, { target: { value: "CLEAR ENCYCLOPEDIA" } });
    expect(screen.getByText("Confirm clear")).toBeDisabled();
    fireEvent.change(confirm, { target: { value: "CLEAR PLACES" } });
    fireEvent.click(screen.getByText("Confirm clear"));
    await screen.findByText(/Places cleared/);
    expect(agent.Encyclopedia.clear).toHaveBeenLastCalledWith("Places");
});

test("warns before restoring a photo backup without managed originals", async () => {
    importJson.mockResolvedValueOnce({ ...preview, missingPhotoAssets: true });
    render(<MemoryRouter><EncyclopediaData /></MemoryRouter>);
    fireEvent.change(screen.getByLabelText("Scope"), { target: { value: "Photos" } });
    chooseFile("photos.json");
    fireEvent.click(screen.getByText("Validate file"));
    expect(await screen.findByText(/no managed photo assets or import sources/)).toBeVisible();
});

test("validates and restores Photos separately and requires CLEAR PHOTOS", async () => {
    const report = { ...preview, received: { ...preview.received, photos: 1, photoVersions: 2, photoAssets: 3, photoImportSources: 4 } };
    importJson.mockResolvedValueOnce(report).mockResolvedValueOnce({ ...report, dryRun: false, restored: true });
    render(<MemoryRouter><EncyclopediaData /></MemoryRouter>);
    fireEvent.change(screen.getByLabelText("Scope"), { target: { value: "Photos" } });
    const file = chooseFile("photos.json");
    fireEvent.click(screen.getByText("Validate file"));
    expect(await screen.findByRole("row", { name: "Photo versions 2" })).toBeVisible();
    expect(screen.getByRole("row", { name: "Photo assets 3" })).toBeVisible();
    expect(screen.getByRole("row", { name: "Photo import sources 4" })).toBeVisible();
    expect(screen.queryByRole("row", { name: "Terms 0" })).toBeNull();
    expect(screen.queryByRole("row", { name: "People 2" })).toBeNull();
    expect(importJson).toHaveBeenCalledWith(file, true, "Photos");
    expect(screen.getByText("Restore Photos")).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Restore purpose"), { target: { value: "DisasterRecovery" } });
    fireEvent.click(screen.getByText("Restore Photos"));
    await screen.findByText("Photos restored.");
    expect(importJson).toHaveBeenCalledWith(file, false, "Photos", "DisasterRecovery");
    fireEvent.click(screen.getByText("Clear Photos"));
    const confirm = screen.getByLabelText("Type CLEAR PHOTOS to confirm");
    fireEvent.change(confirm, { target: { value: "CLEAR ENCYCLOPEDIA" } });
    expect(screen.getByText("Confirm clear")).toBeDisabled();
    fireEvent.change(confirm, { target: { value: "CLEAR PHOTOS" } });
    fireEvent.click(screen.getByText("Confirm clear"));
    await screen.findByText(/Photos cleared/);
    expect(agent.Encyclopedia.clear).toHaveBeenLastCalledWith("Photos");
});

test("restores an independent copy without activating the backup repository", async () => {
    const report = { ...preview, backupRepositoryId: "original" };
    importJson.mockResolvedValueOnce(report).mockResolvedValueOnce({ ...report, dryRun: false, restored: true, restorePairing: false });
    render(<MemoryRouter><EncyclopediaData /></MemoryRouter>);
    fireEvent.change(screen.getByLabelText("Scope"), { target: { value: "Entire" } });
    const file = chooseFile("all.json");
    fireEvent.click(screen.getByText("Validate file"));
    fireEvent.change(await screen.findByLabelText("Restore purpose"), { target: { value: "IndependentCopy" } });
    fireEvent.click(screen.getByText("Restore Entire Encyclopedia"));
    expect(await screen.findByText(/Catalog unpaired/)).toBeVisible();
    expect(importJson).toHaveBeenCalledWith(file, false, "Entire", "IndependentCopy");
});

test("links place findings and warns about older combined backups", async () => {
    const check = agent.Encyclopedia.check as jest.MockedFunction<typeof agent.Encyclopedia.check>;
    check.mockResolvedValueOnce({
        people: 0, personVersions: 0, relations: 0, relationVersions: 0, terms: 0, termVersions: 0, termRelations: 0, termRelationVersions: 0,
        places: 2, placeVersions: 2, photos: 0, photoVersions: 0, findings: [{
            rule: "place.content", recordName: "Oslo", message: "Invalid latitude.", placeId: "oslo",
            personId: null, relationId: null, profileOn: null, intervals: []
        }]
    });
    render(<MemoryRouter><EncyclopediaData /></MemoryRouter>);
    fireEvent.change(screen.getByLabelText("Scope"), { target: { value: "Places" } });
    fireEvent.click(screen.getByText("Check data"));
    expect(await screen.findByRole("link", { name: "Oslo" })).toHaveAttribute("href", "/places/oslo");
    expect(check).toHaveBeenCalledWith("Places");
    expect(screen.queryByText("Valid intervals")).toBeNull();
    fireEvent.change(screen.getByLabelText("Scope"), { target: { value: "Entire" } });
    importJson.mockResolvedValueOnce({ ...preview, legacyEntire: true });
    chooseFile("older.json");
    fireEvent.click(screen.getByText("Validate file"));
    expect(await screen.findByText(/older backup contains no Places/)).toBeVisible();
});

test("links photo findings and warns when combined backups omit photos", async () => {
    const check = agent.Encyclopedia.check as jest.MockedFunction<typeof agent.Encyclopedia.check>;
    check.mockResolvedValueOnce({
        people: 0, personVersions: 0, relations: 0, relationVersions: 0, terms: 0, termVersions: 0, termRelations: 0, termRelationVersions: 0,
        places: 0, placeVersions: 0, photos: 2, photoVersions: 2, findings: [{
            rule: "photo.content", recordName: "oslo.jpg", message: "Invalid orientation.", photoId: "oslo",
            personId: null, relationId: null, profileOn: null, intervals: []
        }]
    });
    render(<MemoryRouter><EncyclopediaData /></MemoryRouter>);
    fireEvent.change(screen.getByLabelText("Scope"), { target: { value: "Photos" } });
    fireEvent.click(screen.getByText("Check data"));
    expect(await screen.findByRole("link", { name: "oslo.jpg" })).toHaveAttribute("href", "/photos/oslo");
    expect(check).toHaveBeenCalledWith("Photos");
    expect(screen.getByText(/Checked 2 photos and 2 photo versions/)).toBeVisible();
    fireEvent.change(screen.getByLabelText("Scope"), { target: { value: "Entire" } });
    importJson.mockResolvedValueOnce({ ...preview, missingPhotos: true });
    chooseFile("older.json");
    fireEvent.click(screen.getByText("Validate file"));
    expect(await screen.findByText(/older backup contains no Photos/)).toBeVisible();
});
