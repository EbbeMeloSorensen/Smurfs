import React from "react";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Switch } from "react-router-dom";
import agent from "../../app/api/agent";
import PlacesDashboard from "./PlacesDashboard";
import PlaceDetails from "./PlaceDetails";

jest.mock("../../app/api/agent", () => ({
    __esModule: true,
    default: { Places: { list: jest.fn(), details: jest.fn(), create: jest.fn(), update: jest.fn(), delete: jest.fn() } }
}));

jest.mock("react-infinite-scroller", () => ({ children, hasMore, loadMore }: {
    children: React.ReactNode; hasMore: boolean; loadMore: () => void;
}) => <>{children}{hasMore && <button onClick={loadMore}>Next page</button>}</>);

const places = agent.Places as jest.Mocked<typeof agent.Places>;
const oslo = { id: "1", name: "Oslo", latitude: 59.91, longitude: 0, archiveId: "a1", recordedAt: "2025-01-01", createdAt: "2025-01-01" };
const page = { data: [oslo], pagination: { currentPage: 1, totalPages: 1, itemsPerPage: 25, totalItems: 1 } };

function openPlaces(path = "/places") {
    render(<MemoryRouter initialEntries={[path]}><Switch>
        <Route exact path="/places" component={PlacesDashboard} />
        <Route exact path="/places/new" component={PlaceDetails} />
        <Route path="/places/:id" component={PlaceDetails} />
    </Switch></MemoryRouter>);
}

beforeEach(() => {
    jest.resetAllMocks();
    places.list.mockResolvedValue(page);
    places.details.mockResolvedValue(oslo);
});

afterEach(() => jest.restoreAllMocks());

test("pages and filters places and restores the search after viewing a place", async () => {
    places.list.mockResolvedValueOnce({ ...page, pagination: { ...page.pagination, totalPages: 2 } })
        .mockResolvedValueOnce({ ...page, data: [{ ...oslo, id: "2", name: "Bergen" }] });
    openPlaces();
    fireEvent.click(await screen.findByText("Next page"));
    expect(await screen.findByText("Bergen")).toBeInTheDocument();
    expect(places.list.mock.calls[1][0].get("pageNumber")).toBe("2");
    fireEvent.change(screen.getByLabelText("Name contains"), { target: { value: " Osl " } });
    fireEvent.click(screen.getByLabelText("Newest first"));
    fireEvent.click(screen.getByText("Search"));
    const link = await screen.findByRole("link", { name: "Oslo" });
    expect(link.closest('[role="listitem"]')).toHaveTextContent(/^Oslo$/);
    fireEvent.click(link);
    expect(await screen.findByText("59.91")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Back to Places"));
    expect(await screen.findByDisplayValue("Osl")).toBeInTheDocument();
    expect(screen.getByLabelText("Newest first")).toBeChecked();
    const params = places.list.mock.calls[3][0];
    expect([params.get("pageNumber"), params.get("name"), params.get("sorting")]).toEqual(["1", "Osl", "created"]);
});

test("keeps historical place snapshots read-only", async () => {
    const instant = "2025-01-02T10:00:00.1234567Z";
    openPlaces("/places?knownAt=" + instant);
    fireEvent.click(await screen.findByText("Oslo"));
    expect(places.list.mock.calls[0][0].get("knownAt")).toBe(instant);
    expect(await screen.findByText("59.91")).toBeInTheDocument();
    expect(places.details).toHaveBeenCalledWith("1", instant);
    expect(screen.queryByText("Edit place")).toBeNull();
    expect(screen.queryByText("Delete place")).toBeNull();
    fireEvent.click(screen.getByText("Back to Places"));
    expect(await screen.findByText("Oslo")).toBeInTheDocument();
    expect(screen.queryByText("Create place")).toBeNull();
});

test("creates a place and saves changed coordinates with its archive ID", async () => {
    places.create.mockResolvedValue({ id: "1" });
    places.details.mockResolvedValueOnce(oslo).mockResolvedValueOnce({ ...oslo, latitude: null, longitude: 0 });
    openPlaces("/places?name=Os&sorting=created");
    fireEvent.click(await screen.findByText("Create place"));
    expect(screen.getByRole("button", { name: "Create place" })).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Name"), { target: { value: " Oslo " } });
    fireEvent.change(screen.getByLabelText("Latitude"), { target: { value: "59,91" } });
    fireEvent.change(screen.getByLabelText("Longitude"), { target: { value: "0" } });
    fireEvent.click(screen.getByRole("button", { name: "Create place" }));
    const entry = await screen.findByRole("link", { name: "Oslo" });
    expect(places.details).not.toHaveBeenCalled();
    expect(screen.getByLabelText("Name contains")).toHaveValue("Os");
    expect(screen.getByLabelText("Newest first")).toBeChecked();
    fireEvent.click(entry);
    fireEvent.click(await screen.findByText("Edit place"));
    expect(places.create).toHaveBeenCalledWith({ name: "Oslo", latitude: 59.91, longitude: 0 });
    expect(screen.getByText("Save changes")).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Latitude"), { target: { value: "" } });
    fireEvent.click(screen.getByText("Save changes"));
    expect(await screen.findByText("Unknown")).toBeInTheDocument();
    expect(places.update).toHaveBeenCalledWith("1", { expectedArchiveId: "a1", name: "Oslo", latitude: null, longitude: 0 });
});

test("keeps a conflicting draft until the operator reloads", async () => {
    places.update.mockRejectedValueOnce({ response: { status: 409 } });
    openPlaces("/places/1");
    fireEvent.click(await screen.findByText("Edit place"));
    fireEvent.change(screen.getByLabelText("Name"), { target: { value: "World" } });
    fireEvent.click(screen.getByText("Save changes"));
    expect(await screen.findByText(/This place has changed/)).toBeInTheDocument();
    expect(screen.getByDisplayValue("World")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Reload place"));
    expect(await screen.findByText("Oslo")).toBeInTheDocument();
});

test("deletes only after confirmation and returns to the places list", async () => {
    jest.spyOn(window, "confirm").mockReturnValueOnce(false).mockReturnValueOnce(true);
    places.list.mockResolvedValueOnce({ ...page, data: [] });
    openPlaces("/places/1");
    fireEvent.click(await screen.findByText("Delete place"));
    expect(places.delete).not.toHaveBeenCalled();
    fireEvent.click(screen.getByText("Delete place"));
    await waitFor(() => expect(places.delete).toHaveBeenCalledWith("1"));
    expect(await screen.findByText("No places found.")).toBeInTheDocument();
});

test("validates coordinate bounds and allows a missing latitude", async () => {
    places.create.mockResolvedValue({ id: "1" });
    openPlaces("/places/new");
    const submit = screen.getByRole("button", { name: "Create place" });
    fireEvent.change(screen.getByLabelText("Name"), { target: { value: "Oslo" } });
    expect(submit).toBeEnabled();
    fireEvent.change(screen.getByLabelText("Latitude"), { target: { value: "-90.1" } });
    expect(submit).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Latitude"), { target: { value: "" } });
    fireEvent.change(screen.getByLabelText("Longitude"), { target: { value: "181" } });
    expect(submit).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Longitude"), { target: { value: "-180" } });
    fireEvent.click(submit);
    await screen.findByRole("link", { name: "Oslo" });
    expect(places.create).toHaveBeenCalledWith({ name: "Oslo", latitude: null, longitude: -180 });
});
