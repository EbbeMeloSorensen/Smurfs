import React from "react";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Switch } from "react-router-dom";
import agent from "../../app/api/agent";
import GlossaryDashboard from "./GlossaryDashboard";
import TermDetails from "./TermDetails";

jest.mock("../../app/api/agent", () => ({
    __esModule: true,
    default: { Terms: { list: jest.fn(), details: jest.fn(), create: jest.fn(), update: jest.fn(), delete: jest.fn(),
        relations: jest.fn(), createRelation: jest.fn(), reviseRelation: jest.fn(), deleteRelation: jest.fn() } }
}));

jest.mock("react-infinite-scroller", () => ({ children, hasMore, loadMore }: {
    children: React.ReactNode; hasMore: boolean; loadMore: () => void;
}) => <>{children}{hasMore && <button onClick={loadMore}>Next page</button>}</>);

const terms = agent.Terms as jest.Mocked<typeof agent.Terms>;
const atlas = { id: "1", name: "Atlas", description: "Maps", category: "Geography", source: "Catalogue",
    archiveId: "a1", recordedAt: "2025-01-01", createdAt: "2025-01-01" };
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
    terms.relations.mockResolvedValue({ ...page, data: [] });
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
    const link = await screen.findByRole("link", { name: "Atlas" });
    expect(screen.queryByText("Geography")).toBeNull();
    expect(screen.queryByText("Maps")).toBeNull();
    expect(screen.queryByText("Catalogue")).toBeNull();
    fireEvent.click(link);
    expect(terms.list.mock.calls[0][0].get("knownAt")).toBe(instant);
    expect(await screen.findByText("Maps")).toBeInTheDocument();
    expect(terms.details).toHaveBeenCalledWith("1", instant);
    expect(screen.getByText("Geography")).toBeInTheDocument();
    expect(screen.getByText("Catalogue")).toBeInTheDocument();
    expect(screen.queryByText("Edit term")).toBeNull();
    expect(screen.queryByText("Delete term")).toBeNull();
    fireEvent.click(screen.getByText("Back to Glossary"));
    expect(await screen.findByText("Atlas")).toBeInTheDocument();
    expect(screen.queryByText("Create term")).toBeNull();
});

test("creates a term and saves a changed description with its archive ID", async () => {
    terms.create.mockResolvedValue({ id: "1" });
    terms.details.mockResolvedValueOnce(atlas).mockResolvedValueOnce({ ...atlas, description: null });
    openGlossary("/glossary?name=At&sorting=created");
    fireEvent.click(await screen.findByText("Create term"));
    expect(screen.getByRole("button", { name: "Create term" })).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Name"), { target: { value: " Atlas " } });
    fireEvent.change(screen.getByLabelText("Description"), { target: { value: "Maps" } });
    fireEvent.change(screen.getByLabelText("Category"), { target: { value: "Geography" } });
    fireEvent.change(screen.getByLabelText("Source"), { target: { value: "Catalogue" } });
    fireEvent.click(screen.getByRole("button", { name: "Create term" }));
    const entry = await screen.findByRole("link", { name: "Atlas" });
    expect(terms.details).not.toHaveBeenCalled();
    expect(screen.getByLabelText("Name contains")).toHaveValue("At");
    expect(screen.getByLabelText("Newest first")).toBeChecked();
    fireEvent.click(entry);
    fireEvent.click(await screen.findByText("Edit term"));
    expect(terms.create).toHaveBeenCalledWith({ name: "Atlas", description: "Maps", category: "Geography", source: "Catalogue" });
    expect(screen.getByText("Save changes")).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Description"), { target: { value: "" } });
    fireEvent.click(screen.getByText("Save changes"));
    expect(await screen.findByText("No description.")).toBeInTheDocument();
    expect(terms.update).toHaveBeenCalledWith("1", {
        expectedArchiveId: "a1", name: "Atlas", description: null, category: "Geography", source: "Catalogue"
    });
});

test.each(["Category", "Source"])("clears only %s without changing the other fields", async field => {
    openGlossary("/glossary/1");
    fireEvent.click(await screen.findByText("Edit term"));
    expect(screen.getByLabelText("Category")).toHaveValue("Geography");
    expect(screen.getByLabelText("Source")).toHaveValue("Catalogue");
    fireEvent.change(screen.getByLabelText(field), { target: { value: "" } });
    fireEvent.click(screen.getByText("Save changes"));
    expect(await screen.findByText("Edit term")).toBeInTheDocument();
    expect(terms.update).toHaveBeenCalledWith("1", {
        expectedArchiveId: "a1", name: "Atlas", description: "Maps",
        category: "Geography", source: "Catalogue", [field.toLowerCase()]: null
    });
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

const map = { ...atlas, id: "2", name: "Map", archiveId: "a2" };
const relation = {
    id: "r1", archiveId: "v1", subjectTermId: "1", objectTermId: "2",
    subjectName: "Atlas", objectName: "Map", description: "contains"
};
const relationPage = { ...page, data: [relation] };

test("pages both relation directions and follows term links within the historical search", async () => {
    const instant = "2025-01-02T10:00:00.1234567Z";
    const search = "?name=Atl&sorting=created&knownAt=" + instant;
    terms.details.mockResolvedValueOnce(atlas).mockResolvedValueOnce(map);
    terms.relations.mockResolvedValueOnce({ ...relationPage, pagination: { ...page.pagination, totalPages: 2 } })
        .mockResolvedValueOnce({ ...page, data: [{
            ...relation, id: "r2", subjectTermId: "3", objectTermId: "1",
            subjectName: "Index", objectName: "Atlas", description: "references"
        }] });
    openGlossary("/glossary/1" + search);
    const link = await screen.findByRole("link", { name: "Map" });
    expect(link.parentElement).toHaveTextContent("Atlas contains Map");
    expect(link).toHaveAttribute("href", "/glossary/2" + search);
    fireEvent.click(screen.getByText("Next page"));
    expect((await screen.findByText("Index")).parentElement).toHaveTextContent("Index references Atlas");
    expect(terms.relations).toHaveBeenNthCalledWith(2, "1", instant, 2);
    for (const action of ["Add relation", "Edit", "Delete"]) expect(screen.queryByText(action)).toBeNull();
    fireEvent.click(link);
    await screen.findByRole("heading", { name: "Map" });
    expect(terms.details).toHaveBeenLastCalledWith("2", instant);
    expect(terms.relations).toHaveBeenLastCalledWith("2", instant, 1);
    expect(screen.getByText("Back to Glossary")).toHaveAttribute("href", "/glossary" + search);
});

test("searches other terms and creates a relation in the chosen direction", async () => {
    terms.list.mockResolvedValueOnce({ ...page, pagination: { ...page.pagination, totalPages: 2 } })
        .mockResolvedValueOnce({ ...page, data: [map] });
    terms.createRelation.mockResolvedValueOnce({ id: "r1", archiveId: "v1" });
    openGlossary("/glossary/1");
    fireEvent.click(await screen.findByText("Add relation"));
    fireEvent.change(screen.getByLabelText("Find the other term by name"), { target: { value: " a " } });
    fireEvent.click(screen.getByText("Find terms"));
    fireEvent.click(await screen.findByText("Load more terms"));
    const other = await screen.findByLabelText("Other term");
    expect(other).not.toHaveTextContent("Atlas");
    expect(terms.list.mock.calls[1][0].get("name")).toBe("a");
    expect(terms.list.mock.calls[1][0].get("pageNumber")).toBe("2");
    expect(screen.getByText("Save relation")).toBeDisabled();
    fireEvent.change(other, { target: { value: "2" } });
    fireEvent.change(screen.getByLabelText(/Which term/), { target: { value: "other" } });
    fireEvent.change(screen.getByLabelText("Description"), { target: { value: " appears in " } });
    fireEvent.click(screen.getByText("Save relation"));
    await waitFor(() => expect(terms.relations).toHaveBeenCalledTimes(2));
    expect(terms.createRelation).toHaveBeenCalledWith({ subjectTermId: "2", objectTermId: "1", description: "appears in" });
});

test("revises only the relation wording and handles stale archive IDs", async () => {
    terms.relations.mockResolvedValue(relationPage);
    terms.reviseRelation.mockRejectedValueOnce({ isAxiosError: true, response: { status: 409 } })
        .mockResolvedValueOnce({ id: "r1", archiveId: "v3" });
    openGlossary("/glossary/1");
    fireEvent.click(await screen.findByText("Edit"));
    expect(screen.queryByLabelText("Other term")).toBeNull();
    fireEvent.change(screen.getByLabelText("Description"), { target: { value: " includes " } });
    fireEvent.click(screen.getByText("Save relation"));
    await screen.findByText(/This relation changed/);
    expect(screen.getByText("Save relation")).toBeDisabled();
    terms.relations.mockResolvedValueOnce({ ...page, data: [{ ...relation, archiveId: "v2" }] });
    fireEvent.click(screen.getByText("Reload relations"));
    fireEvent.click(await screen.findByText("Edit"));
    fireEvent.change(screen.getByLabelText("Description"), { target: { value: " includes " } });
    fireEvent.click(screen.getByText("Save relation"));
    await waitFor(() => expect(terms.relations).toHaveBeenCalledTimes(3));
    expect(terms.reviseRelation).toHaveBeenLastCalledWith("r1", { expectedArchiveId: "v2", description: "includes" });
});

test("confirms deletion of the relation without deleting a term", async () => {
    terms.relations.mockResolvedValueOnce(relationPage);
    jest.spyOn(window, "confirm").mockReturnValueOnce(false).mockReturnValueOnce(true);
    openGlossary("/glossary/1");
    fireEvent.click(await screen.findByText("Delete"));
    expect(terms.deleteRelation).not.toHaveBeenCalled();
    fireEvent.click(screen.getByText("Delete"));
    await screen.findByText("No relations found.");
    expect(terms.deleteRelation).toHaveBeenCalledWith("r1");
    expect(terms.delete).not.toHaveBeenCalled();
});
