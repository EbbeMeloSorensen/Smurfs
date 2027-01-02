import React from "react";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Switch } from "react-router-dom";
import agent from "../../app/api/agent";
import PhotosDashboard from "./PhotosDashboard";
import PhotoDetails from "./PhotoDetails";

jest.mock("../../app/api/agent", () => ({
    __esModule: true,
    default: { Photos: { folders: jest.fn(), preview: jest.fn(), apply: jest.fn(), asset: jest.fn(), sources: jest.fn(), list: jest.fn(), details: jest.fn(), create: jest.fn(), update: jest.fn(), delete: jest.fn() } }
}));

jest.mock("react-infinite-scroller", () => ({ children, hasMore, loadMore }: {
    children: React.ReactNode; hasMore: boolean; loadMore: () => void;
}) => <>{children}{hasMore && <button onClick={loadMore}>Next page</button>}</>);

const photos = agent.Photos as jest.Mocked<typeof agent.Photos>;
const oslo = {
    id: "1", archiveId: "a1", recordedAt: "2025-01-01", createdAt: "2025-01-01",
    filePath: "Oslo", title: "Harbour", latitude: 59.91, longitude: 0, fileSize: 5000000000,
    dateTaken: "2020-07-29T09:02:19.804282", utcOffset: "-03:30:00", description: null,
    category: null, source: null, photographer: null, copyright: null, altitude: null,
    width: null, height: null, orientation: null, fileType: null, cameraMake: null, cameraModel: null, fileHash: null
};
const page = { data: [oslo], pagination: { currentPage: 1, totalPages: 1, itemsPerPage: 25, totalItems: 1 } };

function openPhotos(path = "/photos") {
    render(<MemoryRouter initialEntries={[path]}><Switch>
        <Route exact path="/photos" component={PhotosDashboard} />
        <Route exact path="/photos/new" component={PhotoDetails} />
        <Route path="/photos/:id" component={PhotoDetails} />
    </Switch></MemoryRouter>);
}

beforeEach(() => {
    jest.resetAllMocks();
    photos.list.mockResolvedValue(page);
    photos.details.mockResolvedValue(oslo);
});

afterEach(() => jest.restoreAllMocks());

test("pages and filters photos and restores the search after viewing a photo", async () => {
    photos.list.mockResolvedValueOnce({ ...page, pagination: { ...page.pagination, totalPages: 2 } })
        .mockResolvedValueOnce({ ...page, data: [{ ...oslo, id: "2", filePath: "Bergen" }] });
    openPhotos();
    fireEvent.click(await screen.findByText("Next page"));
    expect(photos.list.mock.calls[0][0].get("sorting")).toBe("filePath");
    expect(await screen.findByText("Bergen")).toBeInTheDocument();
    expect(photos.list.mock.calls[1][0].get("pageNumber")).toBe("2");
    fireEvent.change(screen.getByLabelText("File path contains"), { target: { value: " Osl " } });
    fireEvent.change(screen.getByLabelText("Title contains"), { target: { value: " Har " } });
    fireEvent.click(screen.getByLabelText("Newest first"));
    fireEvent.click(screen.getByText("Search"));
    const link = await screen.findByRole("link", { name: "Oslo" });
    expect(link.closest('[role="listitem"]')).toHaveTextContent("2020-07-29 09:02:19.804282");
    fireEvent.click(link);
    expect(await screen.findByText("59.91")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Back to Photos"));
    expect(await screen.findByDisplayValue("Osl")).toBeInTheDocument();
    expect(screen.getByLabelText("Newest first")).toBeChecked();
    const params = photos.list.mock.calls[3][0];
    expect(params.get("title")).toBe("Har");
    expect([params.get("pageNumber"), params.get("filePath"), params.get("sorting")]).toEqual(["1", "Osl", "created"]);
});

test("keeps historical photo snapshots read-only", async () => {
    const instant = "2025-01-02T10:00:00.1234567Z";
    openPhotos("/photos?knownAt=" + instant);
    fireEvent.click(await screen.findByText("Oslo"));
    expect(photos.list.mock.calls[0][0].get("knownAt")).toBe(instant);
    expect(await screen.findByText("59.91")).toBeInTheDocument();
    expect(photos.details).toHaveBeenCalledWith("1", instant);
    expect(screen.queryByText("Edit photo")).toBeNull();
    expect(screen.queryByText("Delete photo")).toBeNull();
    fireEvent.click(screen.getByText("Back to Photos"));
    expect(await screen.findByText("Oslo")).toBeInTheDocument();
    expect(screen.queryByText("Create photo")).toBeNull();
});

test("creates a photo and returns to the filtered list", async () => {
    photos.create.mockResolvedValue({ id: "1" });
    openPhotos("/photos?filePath=Osl&title=Har&sorting=created");
    fireEvent.click(await screen.findByText("Create photo"));
    const submit = screen.getByRole("button", { name: "Create photo" });
    expect(submit).toBeDisabled();
    fireEvent.change(screen.getByLabelText("File path"), { target: { value: " Oslo " } });
    fireEvent.change(screen.getByLabelText("Title"), { target: { value: "Harbour" } });
    fireEvent.change(screen.getByLabelText("Latitude"), { target: { value: "59,91" } });
    fireEvent.change(screen.getByLabelText("UTC offset"), { target: { value: "+01:00" } });
    fireEvent.click(submit);
    expect(await screen.findByText("Oslo")).toBeInTheDocument();
    expect(photos.details).not.toHaveBeenCalled();
    expect(screen.getByLabelText("File path contains")).toHaveValue("Osl");
    expect(screen.getByLabelText("Title contains")).toHaveValue("Har");
    expect(screen.getByLabelText("Newest first")).toBeChecked();
    expect(photos.create).toHaveBeenCalledWith(expect.objectContaining({
        filePath: "Oslo", title: "Harbour", latitude: 59.91, longitude: null, utcOffset: "01:00:00"
    }));
});

test("clears a title while retaining capture metadata and the archive ID", async () => {
    photos.details.mockResolvedValueOnce(oslo).mockResolvedValueOnce({ ...oslo, title: null });
    openPhotos("/photos/1");
    fireEvent.click(await screen.findByText("Edit photo"));
    expect(screen.getByText("Save changes")).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Title"), { target: { value: "" } });
    fireEvent.click(screen.getByText("Save changes"));
    expect(await screen.findByText("Edit photo")).toBeInTheDocument();
    expect(photos.update).toHaveBeenCalledWith("1", expect.objectContaining({
        filePath: "Oslo", expectedArchiveId: "a1", title: null, latitude: 59.91, longitude: 0,
        dateTaken: "2020-07-29T09:02:19.804282", utcOffset: "-03:30:00", fileSize: 5000000000
    }));
});

test("keeps a conflicting draft until the operator reloads", async () => {
    photos.update.mockRejectedValueOnce({ response: { status: 409 } });
    openPhotos("/photos/1");
    fireEvent.click(await screen.findByText("Edit photo"));
    fireEvent.change(screen.getByLabelText("File path"), { target: { value: "World" } });
    fireEvent.click(screen.getByText("Save changes"));
    expect(await screen.findByText(/This photo has changed/)).toBeInTheDocument();
    expect(screen.getByDisplayValue("World")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Reload photo"));
    expect(await screen.findByText("Oslo")).toBeInTheDocument();
});

test("deletes only after confirmation and returns to the photos list", async () => {
    jest.spyOn(window, "confirm").mockReturnValueOnce(false).mockReturnValueOnce(true);
    photos.list.mockResolvedValueOnce({ ...page, data: [] });
    openPhotos("/photos/1");
    fireEvent.click(await screen.findByText("Delete photo"));
    expect(photos.delete).not.toHaveBeenCalled();
    fireEvent.click(screen.getByText("Delete photo"));
    await waitFor(() => expect(photos.delete).toHaveBeenCalledWith("1"));
    expect(await screen.findByText("No photos found.")).toBeInTheDocument();
});

test("validates photo metadata and permits a path alone", () => {
    openPhotos("/photos/new");
    const submit = screen.getByRole("button", { name: "Create photo" });
    fireEvent.change(screen.getByLabelText("File path"), { target: { value: "oslo.jpg" } });
    expect(submit).toBeEnabled();
    for (const [label, value] of [["Latitude", "91"], ["Longitude", "-181"], ["EXIF orientation", "9"],
        ["UTC offset", "+14:30"], ["File size (bytes)", "-1"],
        ["Width (pixels)", "0"], ["File hash (SHA-256)", "invalid"]]) {
        const input = screen.getByLabelText(label);
        fireEvent.change(input, { target: { value } });
        expect(submit).toBeDisabled();
        fireEvent.change(input, { target: { value: "" } });
        expect(submit).toBeEnabled();
    }
    fireEvent.change(screen.getByLabelText("Date precision"), { target: { value: "Timestamp" } });
    fireEvent.change(screen.getByLabelText("Date taken"), { target: { value: "2024-02-31 10:00" } });
    expect(submit).toBeDisabled();
});

const managed = { ...oslo, photoAssetId: "asset1", managedRelativePath: "Photos/1973/Scan.tif" };
const asset = {
    id: "asset1", relativePath: managed.managedRelativePath, createdAt: "2025-01-01",
    fileType: "TIFF", fileSize: 1024, width: 640, height: 480, fileHash: "a".repeat(64),
    cameraMake: null, cameraModel: null, orientation: null
};
const occurrence = {
    id: "source1", sourceId: "collection1", photoAssetId: "asset1", originalFileName: "Scan.tif",
    originalRelativePath: "Album/Scan.tif", importedAt: "2025-01-01T10:00:00Z", extractedMetadata: '{"year":1973}'
};

test("shows managed placement and multiple import occurrences without rendering markup", async () => {
    photos.details.mockResolvedValue(managed);
    photos.asset.mockResolvedValue(asset);
    photos.sources.mockResolvedValue([occurrence, { ...occurrence, id: "source2", sourceId: "collection2",
        originalFileName: "Copy.tif", originalRelativePath: "Inbox/Copy.tif", extractedMetadata: "<b>raw</b>" }]);
    openPhotos("/photos/1");
    expect(await screen.findByText("2 occurrences of this original in 2 source collections.")).toBeInTheDocument();
    expect(photos.asset).toHaveBeenCalledWith("asset1");
    expect(photos.sources).toHaveBeenCalledWith("asset1");
    for (const text of ["asset1", "Photos/1973/Scan.tif", "Photos/2020", "Relocation pending", "TIFF",
        "640 \u00d7 480 px", asset.fileHash, "Scan.tif", "Album/Scan.tif", "collection1", "collection2", "Inbox/Copy.tif"]) {
        expect(screen.getByText(text)).toBeInTheDocument();
    }
    expect(screen.getAllByText(occurrence.importedAt)).toHaveLength(2);
    expect(screen.getByText(/"year": 1973/)).toBeInTheDocument();
    expect(screen.getByText("<b>raw</b>").tagName).toBe("PRE");
    fireEvent.click(screen.getByText("Edit photo"));
    for (const label of ["File path", "File size (bytes)", "File hash (SHA-256)"]) {
        expect(screen.getByLabelText(label)).toHaveAttribute("readonly");
    }
    expect(screen.getByLabelText("Title")).not.toHaveAttribute("readonly");
});

test("shows named collections and preserves unnamed source identities", async () => {
    photos.details.mockResolvedValue(managed);
    photos.asset.mockResolvedValue(asset);
    photos.sources.mockResolvedValue([{ ...occurrence, sourceName: "Family inbox" },
        { ...occurrence, id: "another", sourceId: "older-source", sourceName: null }]);
    openPhotos("/photos/1");
    expect(await screen.findByText("Family inbox")).toBeInTheDocument();
    const id = screen.getByText("collection1");
    expect(id.closest("details")).not.toHaveAttribute("open");
    fireEvent.click(screen.getByText("Collection ID"));
    expect(id.closest("details")).toHaveAttribute("open");
    expect(screen.getByText("older-source")).toBeVisible();
    expect(screen.getByText("2 occurrences of this original in 2 source collections.")).toBeInTheDocument();
});

test("shows a pending folder change within the same year", async () => {
    photos.details.mockResolvedValue({ ...managed, dateTaken: null, confirmedCaptureYear: 1973, desiredSubfolder: "Italy" });
    photos.asset.mockResolvedValue({ ...asset, relativePath: "Photos/1973/Family holiday/Scan.tif" });
    photos.sources.mockResolvedValue([]);
    openPhotos("/photos/1");
    expect(await screen.findByText("Photos/1973/Italy")).toBeInTheDocument();
    expect(await screen.findByText("Relocation pending")).toBeInTheDocument();
});

test("keeps the registered descriptive folder when the accepted year changes", async () => {
    photos.details.mockResolvedValue({ ...managed, dateTaken: null, confirmedCaptureYear: 1975 });
    photos.asset.mockResolvedValue({ ...asset, relativePath: "Photos/1973/Family holiday/Scan.tif" });
    photos.sources.mockResolvedValue([]);
    openPhotos("/photos/1");
    expect(await screen.findByText("Photos/1975/Family holiday")).toBeInTheDocument();
    expect(await screen.findByText("Relocation pending")).toBeInTheDocument();
});

test("uses the confirmed calendar year for managed placement without a timestamp", async () => {
    photos.details.mockResolvedValue({ ...managed, dateTaken: null, confirmedCaptureYear: 1975 });
    photos.asset.mockResolvedValue({ ...asset, relativePath: "Photos/1975/Scan.tif" });
    photos.sources.mockResolvedValue([]);
    openPhotos("/photos/1");
    expect(await screen.findByText("Photos/1975")).toBeInTheDocument();
    expect(await screen.findByText("Current")).toBeInTheDocument();
});

test("handles unknown years and empty provenance", async () => {
    photos.details.mockResolvedValue({ ...managed, dateTaken: null });
    photos.asset.mockResolvedValue({ ...asset, relativePath: "Photos\\UnknownYear\\Scan.tif" });
    photos.sources.mockResolvedValue([]);
    openPhotos("/photos/1");
    expect(await screen.findByText("No import occurrences recorded.")).toBeInTheDocument();
    expect(screen.getByText("Photos/UnknownYear")).toBeInTheDocument();
    expect(screen.getByText("Current")).toBeInTheDocument();
});

test("keeps historical fields separate from current managed data", async () => {
    photos.details.mockResolvedValue(managed);
    photos.asset.mockResolvedValue(asset);
    photos.sources.mockResolvedValue([{ ...occurrence, extractedMetadata: null }]);
    openPhotos("/photos/1?knownAt=2025-01-02");
    expect(await screen.findByText("No extracted metadata.")).toBeInTheDocument();
    expect(screen.getByText("Folder for snapshot date")).toBeInTheDocument();
    expect(screen.getByText(asset.relativePath)).toBeInTheDocument();
    expect(screen.queryByText("Relocation pending")).not.toBeInTheDocument();
    expect(screen.queryByText("Edit photo")).not.toBeInTheDocument();
});

test("retries asset and provenance failures independently", async () => {
    photos.details.mockResolvedValue(managed);
    photos.asset.mockRejectedValueOnce(new Error()).mockResolvedValue(asset);
    photos.sources.mockRejectedValueOnce(new Error()).mockResolvedValue([occurrence]);
    openPhotos("/photos/1");
    fireEvent.click(await screen.findByText("Retry provenance"));
    expect(await screen.findByText("Album/Scan.tif")).toBeInTheDocument();
    expect(photos.asset).toHaveBeenCalledTimes(1);
    fireEvent.click(screen.getByText("Retry original"));
    expect(await screen.findByText(asset.fileHash)).toBeInTheDocument();
    expect(photos.sources).toHaveBeenCalledTimes(2);
    expect(photos.details).toHaveBeenCalledTimes(1);
});

test("leaves legacy registrations independent of managed lookups", async () => {
    openPhotos("/photos/1");
    expect(await screen.findByText(/Legacy registration/)).toBeInTheDocument();
    expect(photos.asset).not.toHaveBeenCalled();
    expect(photos.sources).not.toHaveBeenCalled();
    fireEvent.click(screen.getByText("Edit photo"));
    expect(screen.getByLabelText("File path")).not.toHaveAttribute("readonly");
});

const estimated = {
    ...oslo, dateTaken: null, utcOffset: null, dateTakenEvidence: "Album\nPage 4",
    captureDate: {
        precision: "Year" as const, nominalYear: 1965, nominalMonth: null, nominalDay: null,
        earliestDate: "1963-01-01", latestDate: "1967-12-31"
    }
};

function enter(label: string, value: string) {
    fireEvent.change(screen.getByLabelText(label), { target: { value } });
}

test("shows estimates and evidence in a read-only historical photo", async () => {
    photos.list.mockResolvedValue({ ...page, data: [estimated] });
    photos.details.mockResolvedValue(estimated);
    openPhotos("/photos?knownAt=2025-01-02");
    const summary = "Circa 1965 (1 January 1963 \u2013 31 December 1967)";
    expect(await screen.findByText(summary)).toBeInTheDocument();
    fireEvent.click(screen.getByText("Oslo"));
    expect(await screen.findByText("Album Page 4")).toBeInTheDocument();
    expect(screen.getByText(summary)).toBeInTheDocument();
    expect(screen.queryByText("Edit photo")).toBeNull();
    expect(screen.queryByLabelText("Date precision")).toBeNull();
});

test("records an approximate month with optional validated limits", async () => {
    photos.create.mockResolvedValue({ id: "1" });
    openPhotos("/photos/new");
    enter("File path", "family.jpg");
    enter("Date precision", "Month");
    enter("Capture month", "1965-07");
    fireEvent.click(screen.getByLabelText("Approximate"));
    const submit = screen.getByRole("button", { name: "Create photo" });
    expect(submit).toBeEnabled();
    enter("Earliest possible date", "1965-07-14");
    expect(submit).toBeDisabled();
    expect(screen.getByText(/1965-07-01 or earlier/)).toBeInTheDocument();
    enter("Earliest possible date", "1965-06-01");
    enter("Latest possible date", "1965-07-30");
    expect(submit).toBeDisabled();
    enter("Latest possible date", "1965-08-31");
    enter("Dating evidence", "Summer diary");
    fireEvent.click(submit);
    await screen.findByText("Oslo");
    expect(photos.create).toHaveBeenCalledWith(expect.objectContaining({
        dateTaken: null, dateTakenEvidence: "Summer diary",
        captureDate: {
            precision: "Month", nominalYear: 1965, nominalMonth: 7, nominalDay: null,
            earliestDate: "1965-06-01", latestDate: "1965-08-31"
        }
    }));
});

test("preserves the date for evidence-only edits and refreshes the version", async () => {
    photos.details.mockResolvedValueOnce(estimated).mockResolvedValueOnce({
        ...estimated, dateTakenEvidence: "Family diary", archiveId: "a2"
    });
    openPhotos("/photos/1");
    fireEvent.click(await screen.findByText("Edit photo"));
    expect(screen.getByLabelText("Date precision")).toHaveValue("Year");
    expect(screen.getByLabelText("Capture year")).toHaveValue("1965");
    expect(screen.getByLabelText("Approximate")).toBeChecked();
    expect(screen.getByLabelText("Dating evidence")).toHaveValue("Album\nPage 4");
    expect(screen.getByText("Save changes")).toBeDisabled();
    enter("Dating evidence", "Family diary");
    fireEvent.click(screen.getByText("Save changes"));
    await waitFor(() => expect(screen.getByText("Family diary", { selector: "dd" })).toBeInTheDocument());
    expect(photos.update).toHaveBeenCalledWith("1", expect.objectContaining({
        expectedArchiveId: "a1", dateTaken: null, captureDate: estimated.captureDate, dateTakenEvidence: "Family diary"
    }));
});

test("edits a descriptive folder and preserves the draft on a stale save", async () => {
    photos.details.mockResolvedValue({ ...managed, desiredSubfolder: "Italy" });
    photos.asset.mockResolvedValue(asset);
    photos.sources.mockResolvedValue([]);
    photos.update.mockRejectedValueOnce({ response: { status: 409 } });
    openPhotos("/photos/1");
    fireEvent.click(await screen.findByText("Edit photo"));
    expect(screen.getByLabelText("Descriptive folder")).toHaveValue("Italy");
    for (const invalid of ["../Rome", "NUL.jpg", "trailing.", " leading", "a".repeat(256)]) {
        enter("Descriptive folder", invalid);
        expect(screen.getByText("Save changes")).toBeDisabled();
    }
    enter("Descriptive folder", "Rome 2020");
    expect(screen.getByText("Photos/2020/Rome 2020")).toBeVisible();
    fireEvent.click(screen.getByText("Save changes"));
    await screen.findByText("Reload photo");
    expect(photos.update).toHaveBeenCalledWith("1", expect.objectContaining({ expectedArchiveId: "a1", desiredSubfolder: "Rome 2020" }));
    expect(screen.getByLabelText("Descriptive folder")).toHaveValue("Rome 2020");
    expect(screen.getByText("Save changes")).toBeDisabled();
});

test("clears a managed descriptive folder with an explicit null", async () => {
    photos.details.mockResolvedValue({ ...managed, desiredSubfolder: "Italy" });
    photos.asset.mockResolvedValue(asset);
    photos.sources.mockResolvedValue([]);
    openPhotos("/photos/1");
    fireEvent.click(await screen.findByText("Edit photo"));
    fireEvent.click(screen.getByText("Clear folder"));
    expect(screen.getByText("Photos/2020")).toBeVisible();
    fireEvent.click(screen.getByText("Save changes"));
    await screen.findByText("Edit photo");
    expect(photos.update).toHaveBeenCalledWith("1", expect.objectContaining({ desiredSubfolder: null }));
});

test("selects pending relocations and preserves the selection on return", async () => {
    const row = { ...managed, expectedFolder: "Photos/2020/Italy", differsFromExpectedFolder: true };
    photos.list.mockResolvedValue({ ...page, data: [row] });
    openPhotos();
    await screen.findByText("Oslo");
    fireEvent.click(screen.getByLabelText("Pending relocations only"));
    fireEvent.click(screen.getByText("Search"));
    expect(await screen.findByText(/Pending relocations · 1/)).toBeVisible();
    expect(photos.list.mock.calls[1][0].get("pendingRelocation")).toBe("true");
    expect(screen.getByText("Photos/2020/Italy")).toBeVisible();
    fireEvent.click(screen.getByRole("link", { name: "Oslo" }));
    fireEvent.click(await screen.findByText("Back to Photos"));
    expect(await screen.findByLabelText("Pending relocations only")).toBeChecked();
    enter("Known at", "historical");
    expect(screen.queryByLabelText("Pending relocations only")).toBeNull();
});

test("explicitly clears the calendar and evidence on a managed original", async () => {
    photos.details.mockResolvedValue({ ...estimated, photoAssetId: "asset1" });
    photos.asset.mockResolvedValue(asset);
    photos.sources.mockResolvedValue([]);
    openPhotos("/photos/1");
    fireEvent.click(await screen.findByText("Edit photo"));
    expect(screen.getByLabelText("File path")).toHaveAttribute("readonly");
    enter("Date precision", "Unknown");
    enter("Dating evidence", "");
    fireEvent.click(screen.getByText("Save changes"));
    await screen.findByText("Edit photo");
    expect(photos.update).toHaveBeenCalledWith("1", expect.objectContaining({
        expectedArchiveId: "a1", filePath: "Oslo", dateTaken: null, dateTakenEvidence: null, captureDate: null
    }));
});

test("changes a camera timestamp to a calendar day without retaining a time or offset", async () => {
    openPhotos("/photos/1");
    fireEvent.click(await screen.findByText("Edit photo"));
    enter("Date precision", "Day");
    enter("Capture day", "1900-02-29");
    expect(screen.getByText("Save changes")).toBeDisabled();
    enter("Capture day", "2000-02-29");
    fireEvent.click(screen.getByText("Save changes"));
    await screen.findByText("Edit photo");
    expect(photos.update).toHaveBeenCalledWith("1", expect.objectContaining({
        dateTaken: null, utcOffset: null,
        captureDate: {
            precision: "Day", earliestDate: "2000-02-29", latestDate: "2000-02-29",
            nominalYear: null, nominalMonth: null, nominalDay: null
        }
    }));
});

test("validates ranges and saves an open lower bound", async () => {
    photos.details.mockResolvedValue(estimated);
    openPhotos("/photos/1");
    fireEvent.click(await screen.findByText("Edit photo"));
    enter("Date precision", "Range");
    const save = screen.getByText("Save changes");
    expect(save).toBeDisabled();
    enter("Latest possible date", "1972-03-14");
    enter("Earliest possible date", "1972-03-15");
    expect(save).toBeDisabled();
    enter("Earliest possible date", "");
    fireEvent.click(save);
    await screen.findByText("Edit photo");
    expect(photos.update).toHaveBeenCalledWith("1", expect.objectContaining({
        captureDate: {
            precision: "Range", earliestDate: null, latestDate: "1972-03-14",
            nominalYear: null, nominalMonth: null, nominalDay: null
        }
    }));
});

test("keeps an uncertain date draft on conflict and reloads the winning version", async () => {
    photos.details.mockResolvedValueOnce(estimated).mockResolvedValueOnce(oslo);
    photos.update.mockRejectedValueOnce({ response: { status: 409 } });
    openPhotos("/photos/1");
    fireEvent.click(await screen.findByText("Edit photo"));
    enter("Capture year", "1966");
    fireEvent.click(screen.getByText("Save changes"));
    expect(await screen.findByText("Reload photo")).toBeInTheDocument();
    expect(screen.getByLabelText("Capture year")).toHaveValue("1966");
    expect(screen.getByText("Save changes")).toBeDisabled();
    fireEvent.click(screen.getByText("Reload photo"));
    expect(await screen.findByText("2020-07-29 09:02:19.804282")).toBeInTheDocument();
});

test("combines definite capture periods with snapshot and title across pages", async () => {
    openPhotos("/photos?knownAt=2025-01-02");
    await screen.findByText("Oslo");
    enter("Captured from", "2020");
    enter("Captured through", "2020-02");
    enter("Match dates", "definite");
    enter("Title contains", "Har");
    photos.list.mockResolvedValueOnce({ ...page, pagination: { ...page.pagination, totalPages: 2 } })
        .mockResolvedValueOnce({ ...page, data: [] });
    fireEvent.click(screen.getByText("Search"));
    fireEvent.click(await screen.findByText("Next page"));
    await waitFor(() => expect(photos.list).toHaveBeenCalledTimes(3));
    const query = photos.list.mock.calls[2][0];
    expect(query.get("captureFrom")).toBe("2020-01-01");
    expect(query.get("captureTo")).toBe("2020-02-29");
    expect(query.get("captureMatch")).toBe("definite");
    expect(query.get("title")).toBe("Har");
    expect(query.get("knownAt")).toBe("2025-01-02");
    expect(query.get("pageNumber")).toBe("2");
    fireEvent.click(screen.getByText("Oslo"));
    fireEvent.click(await screen.findByText("Back to Photos"));
    expect(await screen.findByDisplayValue("2020-02-29")).toBeInTheDocument();
    expect(screen.getByLabelText("Match dates")).toHaveValue("definite");
});

test("rejects impossible and reversed capture dates before searching", async () => {
    openPhotos("/photos?captureFrom=2021-02-29");
    expect(photos.list).not.toHaveBeenCalled();
    expect(screen.getByText("Search")).toBeDisabled();
    enter("Captured from", "2021-03");
    enter("Captured through", "2021-02");
    expect(screen.getByRole("alert")).toHaveTextContent("on or after");
    expect(screen.getByText("Search")).toBeDisabled();
    enter("Captured through", "");
    enter("Capture date", "approximate");
    fireEvent.click(screen.getByText("Search"));
    await screen.findByText("Oslo");
    const query = photos.list.mock.calls[0][0];
    expect(query.get("captureKind")).toBe("approximate");
    expect(query.get("captureFrom")).toBe("2021-03-01");
    expect(query.has("captureTo")).toBe(false);
    expect(query.has("captureMatch")).toBe(false);
});

test("finds undated photos and clears date filters without losing the path", async () => {
    openPhotos("/photos?filePath=Os&captureTo=2020-01-01&captureMatch=definite");
    await screen.findByText("Oslo");
    enter("Capture date", "unknown");
    expect(screen.queryByLabelText("Captured through")).toBeNull();
    fireEvent.click(screen.getByText("Search"));
    await screen.findByText("Oslo");
    const query = photos.list.mock.calls[1][0];
    expect(query.get("captureKind")).toBe("unknown");
    expect(query.has("captureTo")).toBe(false);
    expect(query.has("captureMatch")).toBe(false);
    fireEvent.click(screen.getByText("Clear date filters"));
    fireEvent.click(screen.getByText("Search"));
    await screen.findByText("Oslo");
    expect(photos.list.mock.calls[2][0].get("filePath")).toBe("Os");
    expect(photos.list.mock.calls[2][0].has("captureKind")).toBe(false);
});

test("pins the selected archive and confirms only a reviewed edit", async () => {
    photos.preview.mockResolvedValue({ preview: "approved", mergeCount: 0, rows: [
        { id: "1", path: "Oslo", pending: false, changes: [{ field: "title", before: "Harbour", after: "Port" }] }
    ] });
    photos.apply.mockResolvedValue({ archives: ["a2"] });
    openPhotos();
    fireEvent.click(await screen.findByLabelText("Select Oslo"));
    fireEvent.change(screen.getByRole("combobox", { name: "Title" }), { target: { value: "set" } });
    fireEvent.change(screen.getByLabelText("Title value"), { target: { value: "Port" } });
    fireEvent.click(screen.getByText("Preview changes"));
    expect(await screen.findByText(/Harbour → Port/)).toBeInTheDocument();
    expect(photos.apply).not.toHaveBeenCalled();
    fireEvent.click(screen.getByText("Confirm and save"));
    await screen.findByText(/Saved 1 new versions/);
    expect(photos.apply).toHaveBeenCalledWith(expect.objectContaining({
        selection: { "1": "a1" }, preview: "approved", confirm: true
    }));
});

test("requires explicit merge confirmation for a whole folder", async () => {
    photos.folders.mockResolvedValue([{ path: "Photos/2020/Trip", members: [oslo] }]);
    photos.preview.mockResolvedValue({ preview: "merge", mergeCount: 2, rows: [
        { id: "1", path: "Oslo", pending: true, changes: [{ field: "desiredSubfolder", before: "Trip" }] }
    ] });
    openPhotos();
    fireEvent.click(await screen.findByText("Browse folders"));
    fireEvent.click(await screen.findByText(/Photos\/2020\/Trip/));
    fireEvent.change(screen.getByLabelText("Descriptive folder"), { target: { value: "clear" } });
    fireEvent.click(screen.getByText("Preview changes"));
    expect(await screen.findByText("Confirm and save")).toBeDisabled();
    fireEvent.click(screen.getByLabelText(/Merge with 2/));
    expect(screen.getByText("Confirm and save")).toBeEnabled();
});
