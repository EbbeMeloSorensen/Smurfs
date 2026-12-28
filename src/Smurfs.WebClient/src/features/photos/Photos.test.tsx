import React from "react";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Switch } from "react-router-dom";
import agent from "../../app/api/agent";
import PhotosDashboard from "./PhotosDashboard";
import PhotoDetails from "./PhotoDetails";

jest.mock("../../app/api/agent", () => ({
    __esModule: true,
    default: { Photos: { asset: jest.fn(), sources: jest.fn(), list: jest.fn(), details: jest.fn(), create: jest.fn(), update: jest.fn(), delete: jest.fn() } }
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
    expect(link.closest('[role="listitem"]')).toHaveTextContent(/^Oslo$/);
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
        ["UTC offset", "+14:30"], ["Date taken", "2024-02-31 10:00"], ["File size (bytes)", "-1"],
        ["Width (pixels)", "0"], ["File hash (SHA-256)", "invalid"]]) {
        const input = screen.getByLabelText(label);
        fireEvent.change(input, { target: { value } });
        expect(submit).toBeDisabled();
        fireEvent.change(input, { target: { value: "" } });
        expect(submit).toBeEnabled();
    }
});

const managed = { ...oslo, photoAssetId: "asset1", managedRelativePath: "Originals/1973/Scan.tif" };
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
    for (const text of ["asset1", "Originals/1973/Scan.tif", "Originals/2020", "Relocation pending", "TIFF",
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

test("uses the confirmed calendar year for managed placement without a timestamp", async () => {
    photos.details.mockResolvedValue({ ...managed, dateTaken: null, confirmedCaptureYear: 1975 });
    photos.asset.mockResolvedValue({ ...asset, relativePath: "Originals/1975/Scan.tif" });
    photos.sources.mockResolvedValue([]);
    openPhotos("/photos/1");
    expect(await screen.findByText("Originals/1975")).toBeInTheDocument();
    expect(await screen.findByText("Current")).toBeInTheDocument();
});

test("handles unknown years and empty provenance", async () => {
    photos.details.mockResolvedValue({ ...managed, dateTaken: null });
    photos.asset.mockResolvedValue({ ...asset, relativePath: "Originals\\UnknownYear\\Scan.tif" });
    photos.sources.mockResolvedValue([]);
    openPhotos("/photos/1");
    expect(await screen.findByText("No import occurrences recorded.")).toBeInTheDocument();
    expect(screen.getByText("Originals/UnknownYear")).toBeInTheDocument();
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
