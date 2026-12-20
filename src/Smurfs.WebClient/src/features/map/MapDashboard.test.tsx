import React from "react";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route } from "react-router-dom";
import agent from "../../app/api/agent";
import PlaceDetails from "../places/PlaceDetails";
import MapDashboard, { Marker } from "./MapDashboard";

jest.mock("../../app/api/agent", () => ({
    __esModule: true,
    default: { Places: { list: jest.fn(), details: jest.fn() }, Photos: { list: jest.fn() } }
}));

jest.mock("./MapView", () => ({ markers, onSelect }: {
    markers: Marker[]; onSelect: (items: Marker[]) => void;
}) => <button onClick={() => onSelect(markers)}>{markers.map(m => m.label).join("|")}</button>);

const place = { id: "1", name: "Port", latitude: 0, longitude: 0 };
const photo = { id: "2", title: null, filePath: "Port.jpg", latitude: 0, longitude: 0 };

function showMap() {
    (agent.Places.list as jest.Mock).mockImplementation(async (params: URLSearchParams) => ({
        data: params.get("pageNumber") === "1" ? [{ ...place, name: "Missing", latitude: null }] : [place],
        pagination: { totalPages: 2 }
    }));
    (agent.Photos.list as jest.Mock).mockResolvedValue({ data: [photo], pagination: { totalPages: 1 } });
    (agent.Places.details as jest.Mock).mockResolvedValue(place);
    render(<MemoryRouter initialEntries={["/map"]}>
        <Route exact path="/map" component={MapDashboard} />
        <Route path="/places/:id" component={PlaceDetails} />
    </MemoryRouter>);
}

it("loads every page and toggles coincident places and photos independently", async () => {
    showMap();
    fireEvent.click(await screen.findByText("Port|Port.jpg"));
    expect(screen.getByText("Port.jpg")).toHaveAttribute("href", "/photos/2");
    fireEvent.click(screen.getByLabelText("Places"));
    expect(screen.getByText("Port.jpg")).toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Photos"));
    expect(screen.getByText("Select a layer to show markers.")).toBeInTheDocument();
});

it("preserves the historical map and layer selection through details", async () => {
    showMap();
    await screen.findByText("Port|Port.jpg");
    const time = "2021-04-04T10:34:12";
    fireEvent.change(screen.getByLabelText(/Known at/), { target: { value: time } });
    fireEvent.click(screen.getByText("Search"));
    await screen.findByText("Port|Port.jpg");
    const iso = new Date(time).toISOString();
    for (const list of [agent.Places.list, agent.Photos.list]) {
        expect((list as jest.Mock).mock.calls.slice(-1)[0][0].get("knownAt")).toBe(iso);
    }
    fireEvent.click(screen.getByLabelText("Photos"));
    fireEvent.click(screen.getByText("Port"));
    fireEvent.click(screen.getByRole("link", { name: "Port" }));
    await waitFor(() => expect(agent.Places.details).toHaveBeenCalledWith("1", iso));
    fireEvent.click(await screen.findByText("Back to Map"));
    await screen.findByText("Port");
    expect(screen.getByLabelText("Photos")).not.toBeChecked();
    expect(screen.getByText(/Historical snapshot/)).toBeInTheDocument();
});
