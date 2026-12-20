import React from "react";
import { render, screen, waitFor } from "@testing-library/react";
import { Router } from "react-router-dom";
import { createMemoryHistory } from "history";
import App from "./App";

jest.mock("../stores/store", () => ({
    useStore: () => ({
        commonStore: { token: null, appLoaded: true, setAppLoaded: jest.fn() },
        userStore: { isLoggedIn: true }
    })
}));
jest.mock("../../features/glossary/GlossaryDashboard", () => () => "Glossary");
jest.mock("../../features/glossary/TermDetails", () => () => "Term details");
jest.mock("../../features/places/PlacesDashboard", () => () => "Places");
jest.mock("../../features/places/PlaceDetails", () => () => "Place details");
jest.mock("../../features/map/MapDashboard", () => () => "Map");
jest.mock("../../features/photos/PhotosDashboard", () => () => "Photos");
jest.mock("../../features/photos/PhotoDetails", () => () => "Photo details");
jest.mock("./NavBar", () => () => null);
jest.mock("../../features/people/CreatePersonForm", () => () => "Create person form");
jest.mock("../../features/people/EncyclopediaData", () => () => "Encyclopedia data");
jest.mock("../../features/people/PeopleDashboard", () => () => "People");
jest.mock("../../features/people/PersonDetails", () => () => "Person details");
jest.mock("../../features/people/PersonLifeline", () => () => "Person lifeline");
jest.mock("../common/modals/ModalContainer", () => () => null);
jest.mock("react-toastify", () => ({ ToastContainer: () => null }));
jest.mock("../../features/home/HomePage", () => () => "Home");
jest.mock("../../features/errors/ServerError", () => () => "Server error");
jest.mock("../../features/smurfs/dashboard/SmurfDashboard", () => () => "Smurf overview");
jest.mock("../../features/smurfs/details/SmurfDetails", () => () => "Smurf details");
jest.mock("../../features/smurfs/form/SmurfForm", () => () => "Smurf form");

test.each([
    ["/smurfs", "/smurfs", "Smurf overview"],
    ["/smurfs/new", "/smurfs/new", "Smurf form"],
    ["/smurfs/123", "/smurfs/123", "Smurf details"],
    ["/smurfs/123/edit", "/smurfs/123/edit", "Smurf form"],
    ["/glossary", "/glossary", "Glossary"],
    ["/glossary/new", "/glossary/new", "Term details"],
    ["/glossary/123", "/glossary/123", "Term details"],
    ["/places", "/places", "Places"],
    ["/places/new", "/places/new", "Place details"],
    ["/places/123", "/places/123", "Place details"],
    ["/map", "/map", "Map"],
    ["/photos", "/photos", "Photos"],
    ["/photos/new", "/photos/new", "Photo details"],
    ["/photos/123", "/photos/123", "Photo details"],
    ["/people", "/people", "People"],
    ["/people/new", "/people/new", "Create person form"],
    ["/people/data", "/data-tools", "Encyclopedia data"],
    ["/data-tools", "/data-tools", "Encyclopedia data"],
    ["/people/123", "/people/123", "Person details"],
    ["/people/123/lifeline", "/people/123/lifeline", "Person lifeline"],
    ["/manage/123", "/smurfs/123/edit", "Smurf form"],
    ["/createPerson", "/smurfs/new", "Smurf form"],
    ["/createSmurf", "/smurfs/new", "Smurf form"]
])("routes %s to the correct screen", async (path, expected, screenName) => {
    const history = createMemoryHistory({ initialEntries: [path] });
    render(<Router history={history}><App /></Router>);
    await waitFor(() => expect(history.location.pathname).toBe(expected));
    expect(screen.getByText(screenName)).toBeInTheDocument();
});
