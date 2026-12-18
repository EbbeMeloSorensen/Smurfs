import React from "react";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Switch } from "react-router-dom";
import agent from "../../app/api/agent";
import GlossaryDashboard from "./GlossaryDashboard";
import TermDetails from "./TermDetails";

jest.mock("../../app/api/agent", () => ({
    __esModule: true,
    default: { Terms: { list: jest.fn(), details: jest.fn(), create: jest.fn(), update: jest.fn(), delete: jest.fn() } }
}));

jest.mock("react-infinite-scroller", () => ({ children, hasMore, loadMore }: {
    children: React.ReactNode; hasMore: boolean; loadMore: () => void;
}) => <>{children}{hasMore && <button onClick={loadMore}>Next page</button>}</>);

const terms = agent.Terms as jest.Mocked<typeof agent.Terms>;
const atlas = { id: "1", name: "Atlas", description: "Maps", archiveId: "a1", recordedAt: "2025-01-01", createdAt: "2025-01-01" };
const page = { data: [atlas], pagination: { currentPage: 1, totalPages: 1, itemsPerPage: 25, totalItems: 1 } };

function openGlossary(path = "/glossary") {
    render(<MemoryRouter initialEntries={[path]}><Switch>
        <Route exact path="/glossary" component={GlossaryDashboard} />
        <Route exact path="/glossary/new" component={TermDetails} />
        <Route path="/glossary/:id" component={TermDetails} />
    </Switch></MemoryRouter>);
}

beforeEach(() => {
    jest.resetAllMocks();
    terms.list.mockResolvedValue(page);
    terms.details.mockResolvedValue(atlas);
});

afterEach(() => jest.restoreAllMocks());

test("pages and filters terms and restores the search after viewing a term", async () => {
    terms.list.mockResolvedValueOnce({ ...page, pagination: { ...page.pagination, totalPages: 2 } })
        .mockResolvedValueOnce({ ...page, data: [{ ...atlas, id: "2", name: "Book" }] });
    openGlossary();
    fireEvent.click(await screen.findByText("Next page"));
    expect(await screen.findByText("Book")).toBeInTheDocument();
    expect(terms.list.mock.calls[1][0].get("pageNumber")).toBe("2");
    fireEvent.change(screen.getByLabelText("Name contains"), { target: { value: " Atl " } });
    fireEvent.click(screen.getByLabelText("Newest first"));
    fireEvent.click(screen.getByText("Search"));
    fireEvent.click(await screen.findByRole("link", { name: "Atlas" }));
    expect(await screen.findByText("Maps")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Back to Glossary"));
    expect(await screen.findByDisplayValue("Atl")).toBeInTheDocument();
    expect(screen.getByLabelText("Newest first")).toBeChecked();
    const params = terms.list.mock.calls[3][0];
    expect([params.get("pageNumber"), params.get("name"), params.get("sorting")]).toEqual(["1", "Atl", "created"]);
});

test("keeps historical term snapshots read-only", async () => {
    const instant = "2025-01-02T10:00:00.1234567Z";
    openGlossary("/glossary?knownAt=" + instant);
    fireEvent.click(await screen.findByText("Atlas"));
    expect(terms.list.mock.calls[0][0].get("knownAt")).toBe(instant);
    expect(await screen.findByText("Maps")).toBeInTheDocument();
    expect(terms.details).toHaveBeenCalledWith("1", instant);
    expect(screen.queryByText("Edit term")).toBeNull();
    expect(screen.queryByText("Delete term")).toBeNull();
    fireEvent.click(screen.getByText("Back to Glossary"));
    expect(await screen.findByText("Atlas")).toBeInTheDocument();
    expect(screen.queryByText("Create term")).toBeNull();
});

test("creates a term and saves a changed description with its archive ID", async () => {
    terms.create.mockResolvedValue({ id: "1" });
    terms.details.mockResolvedValueOnce(atlas).mockResolvedValueOnce({ ...atlas, description: null });
    openGlossary();
    fireEvent.click(await screen.findByText("Create term"));
    expect(screen.getByRole("button", { name: "Create term" })).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Name"), { target: { value: " Atlas " } });
    fireEvent.change(screen.getByLabelText("Description"), { target: { value: "Maps" } });
    fireEvent.click(screen.getByRole("button", { name: "Create term" }));
    fireEvent.click(await screen.findByText("Edit term"));
    expect(terms.create).toHaveBeenCalledWith({ name: "Atlas", description: "Maps" });
    expect(screen.getByText("Save changes")).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Description"), { target: { value: "" } });
    fireEvent.click(screen.getByText("Save changes"));
    expect(await screen.findByText("No description.")).toBeInTheDocument();
    expect(terms.update).toHaveBeenCalledWith("1", { expectedArchiveId: "a1", name: "Atlas", description: null });
});

test("keeps a conflicting draft until the operator reloads", async () => {
    terms.update.mockRejectedValueOnce({ response: { status: 409 } });
    openGlossary("/glossary/1");
    fireEvent.click(await screen.findByText("Edit term"));
    fireEvent.change(screen.getByLabelText("Name"), { target: { value: "World" } });
    fireEvent.click(screen.getByText("Save changes"));
    expect(await screen.findByText(/This term has changed/)).toBeInTheDocument();
    expect(screen.getByDisplayValue("World")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Reload term"));
    expect(await screen.findByText("Atlas")).toBeInTheDocument();
});

test("deletes only after confirmation and returns to the glossary", async () => {
    jest.spyOn(window, "confirm").mockReturnValueOnce(false).mockReturnValueOnce(true);
    terms.list.mockResolvedValueOnce({ ...page, data: [] });
    openGlossary("/glossary/1");
    fireEvent.click(await screen.findByText("Delete term"));
    expect(terms.delete).not.toHaveBeenCalled();
    fireEvent.click(screen.getByText("Delete term"));
    await waitFor(() => expect(terms.delete).toHaveBeenCalledWith("1"));
    expect(await screen.findByText("No terms found.")).toBeInTheDocument();
});
