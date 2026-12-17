import React from "react";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Switch } from "react-router-dom";
import agent from "../../app/api/agent";
import { PaginatedResult } from "../../app/models/pagination";
import PeopleDashboard from "./PeopleDashboard";
import CreatePersonForm from "./CreatePersonForm";
import PersonDetails from "./PersonDetails";
import PersonLifeline from "./PersonLifeline";

jest.mock("../../app/api/agent", () => ({
    __esModule: true,
    default: { People: { create: jest.fn(), delete: jest.fn(), relations: jest.fn(),
        createRelation: jest.fn(), deleteRelation: jest.fn(), reviseRelation: jest.fn(), list: jest.fn(), details: jest.fn(), versions: jest.fn(), recordChange: jest.fn(), correctHistory: jest.fn() } }
}));

jest.mock("react-infinite-scroller", () => ({ children, hasMore, loadMore }: {
    children: React.ReactNode; hasMore: boolean; loadMore: () => void;
}) => <>{children}{hasMore && <button onClick={loadMore}>Load next page</button>}</>);

beforeEach(() => {
    (agent.People.versions as jest.MockedFunction<typeof agent.People.versions>).mockResolvedValue([]);
    (agent.People.relations as jest.MockedFunction<typeof agent.People.relations>).mockResolvedValue(new PaginatedResult([], { currentPage: 1, itemsPerPage: 25, totalItems: 0, totalPages: 0 }));
});

test("searches from the first page using the full-name filter and chosen ordering", async () => {
    const list = agent.People.list as jest.MockedFunction<typeof agent.People.list>;
    const pagination = { currentPage: 1, itemsPerPage: 25, totalItems: 2, totalPages: 1 };
    list.mockResolvedValueOnce(new PaginatedResult(
        [{ id: "1", archiveId: "version-1", firstName: "Grace", surname: "Hopper" },
            { id: "3", archiveId: null, firstName: null, surname: null }], pagination
    ));
    list.mockResolvedValueOnce(new PaginatedResult(
        [{ id: "2", archiveId: "version-2", firstName: "Ada", surname: "Lovelace" }], pagination
    ));

    render(<MemoryRouter><PeopleDashboard /></MemoryRouter>);
    expect(await screen.findByText("Grace Hopper")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Data tools" })).toHaveAttribute("href", "/people/data");
    expect(screen.getByText("No profile for this date")).toBeInTheDocument();
    expect(list.mock.calls[0][0].get("sorting")).toBe("name");

    fireEvent.change(screen.getByLabelText("Name contains"), { target: { value: "  Ada Lovelace  " } });
    fireEvent.click(screen.getByLabelText("Newest first"));
    fireEvent.change(screen.getByLabelText("Valid on"), { target: { value: "1840-01-01" } });
    const requestsBeforeToday = list.mock.calls.length;
    fireEvent.click(screen.getByRole("button", { name: "Today" }));
    expect(screen.getByLabelText("Valid on")).toHaveValue(new Date().toISOString().slice(0, 10));
    expect(list).toHaveBeenCalledTimes(requestsBeforeToday);
    expect(screen.queryByRole("button", { name: "Today" })).not.toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Valid on"), { target: { value: "1840-01-01" } });
    fireEvent.click(screen.getByRole("button", { name: "Search" }));

    await waitFor(() => expect(list).toHaveBeenCalledTimes(2));
    const params = list.mock.calls[1][0];
    expect(params.get("fullName")).toBe("Ada Lovelace");
    expect(params.get("pageNumber")).toBe("1");
    expect(params.get("sorting")).toBe("created");
    expect(params.get("validOn")).toBe("1840-01-01");
    expect(await screen.findByText("Ada Lovelace")).toBeInTheDocument();
    expect(screen.queryByText("Grace Hopper")).not.toBeInTheDocument();
});

test("opens a read-only person profile and changes its valid date", async () => {
    const list = agent.People.list as jest.MockedFunction<typeof agent.People.list>;
    const details = agent.People.details as jest.MockedFunction<typeof agent.People.details>;
    const summary = { id: "ada", archiveId: "version-1", firstName: "Ada", surname: "Lovelace" };
    const pagination = { currentPage: 1, itemsPerPage: 25, totalItems: 1, totalPages: 1 };
    list.mockResolvedValue(new PaginatedResult([summary], pagination));
    const profile = {
        ...summary,
        nickname: null,
        category: "Mathematician",
        description: "Wrote about the Analytical Engine.",
        gender: null,
        streetAddress: null,
        postalCode: "0012",
        city: null,
        country: null,
        phoneNumber: null,
        emailAddress: null,
        latestPossibleBirthDate: "1815-12-10",
        earliestPossibleDeathDate: null,
        validFrom: "1815-12-10",
        validTo: "9999-12-31"
    };
    details.mockResolvedValueOnce(profile).mockResolvedValueOnce(null).mockResolvedValueOnce({
        ...profile, archiveId: "version-2", validTo: "1835-01-01", city: "London"
    });

    render(
        <MemoryRouter initialEntries={["/people?validOn=1840-01-01&sorting=created&fullName=Ada"]}>
            <Switch>
                <Route exact path="/people" component={PeopleDashboard} />
                <Route exact path="/people/:id" component={PersonDetails} />
                <Route exact path="/people/:id/lifeline" component={PersonLifeline} />
            </Switch>
        </MemoryRouter>
    );
    fireEvent.click(await screen.findByRole("link", { name: "Ada Lovelace" }));
    expect(await screen.findByRole("heading", { name: "Ada Lovelace" })).toBeInTheDocument();
    const validOn = screen.getByLabelText("Valid on");
    expect(validOn).toHaveValue("1840-01-01");
    expect(details).toHaveBeenLastCalledWith("ada", (validOn as HTMLInputElement).value);
    expect(screen.getByText("Mathematician")).toBeInTheDocument();
    expect(screen.getByText("0012")).toBeInTheDocument();
    expect(screen.getByText("Profile applies from 1815-12-10 onward.")).toBeInTheDocument();
    expect(screen.queryByRole("rowheader", { name: "Valid from" })).not.toBeInTheDocument();
    expect(screen.queryByRole("rowheader", { name: "Valid to" })).not.toBeInTheDocument();
    expect(screen.queryByRole("rowheader", { name: "Nickname" })).not.toBeInTheDocument();
    const relations = agent.People.relations as jest.MockedFunction<typeof agent.People.relations>;
    const createRelation = agent.People.createRelation as jest.MockedFunction<typeof agent.People.createRelation>;
    const reviseRelation = agent.People.reviseRelation as jest.MockedFunction<typeof agent.People.reviseRelation>;
    const relation = {
        id: "marriage", archiveId: "relation-version", subjectPersonId: "ada", objectPersonId: "charles",
        description: "is married to", validFrom: "1835-01-01", validTo: "9999-12-31",
        subjectName: "Ada Lovelace", objectName: "Charles Example"
    };
    expect(relations).toHaveBeenLastCalledWith("ada", "1840-01-01", expect.any(String), 1);
    list.mockResolvedValueOnce(new PaginatedResult([
        { id: "charles", archiveId: "profile", firstName: "Charles", surname: "Example" }
    ], pagination));
    createRelation.mockResolvedValueOnce({ id: relation.id, archiveId: relation.archiveId });
    relations.mockResolvedValueOnce(new PaginatedResult([relation], { ...pagination, totalItems: 2, totalPages: 2 }));
    fireEvent.click(screen.getByRole("button", { name: "Add relation" }));
    fireEvent.change(screen.getByLabelText("Find the other person by name"), { target: { value: "Charles" } });
    fireEvent.click(screen.getByRole("button", { name: "Find people" }));
    fireEvent.change(await screen.findByLabelText("Other person"), { target: { value: "charles" } });
    fireEvent.change(screen.getByLabelText("Description"), { target: { value: "is married to" } });
    fireEvent.change(screen.getByLabelText("Valid to"), { target: { value: "open" } });
    fireEvent.click(screen.getByRole("button", { name: "Save relation" }));
    const loadNext = await screen.findByRole("button", { name: "Load next page" });
    const firstPageRequest = relations.mock.calls[relations.mock.calls.length - 1];
    relations.mockResolvedValueOnce(new PaginatedResult([
        { ...relation, id: "another-relation", description: "knows", objectName: "Another person" }
    ], { ...pagination, currentPage: 2, totalItems: 2, totalPages: 2 }));
    fireEvent.click(loadNext);
    expect(await screen.findByRole("link", { name: "Another person" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Charles Example" })).toBeInTheDocument();
    expect(relations).toHaveBeenLastCalledWith("ada", "1840-01-01", firstPageRequest[2], 2);
    expect(screen.queryByRole("button", { name: "Load next page" })).not.toBeInTheDocument();
    const deleteRelation = agent.People.deleteRelation as jest.MockedFunction<typeof agent.People.deleteRelation>;
    const confirmRelationDelete = jest.spyOn(window, "confirm").mockReturnValueOnce(false).mockReturnValueOnce(true);
    deleteRelation.mockResolvedValueOnce(undefined);
    try {
        fireEvent.click(screen.getAllByRole("button", { name: "Delete" })[1]);
        expect(deleteRelation).not.toHaveBeenCalled();
        relations.mockResolvedValueOnce(new PaginatedResult([relation], pagination));
        fireEvent.click(screen.getAllByRole("button", { name: "Delete" })[1]);
        await waitFor(() => expect(screen.queryByRole("link", { name: "Another person" })).not.toBeInTheDocument());
        expect(deleteRelation).toHaveBeenCalledWith("another-relation");
    } finally {
        confirmRelationDelete.mockRestore();
    }
    fireEvent.click(await screen.findByRole("button", { name: "Edit" }));
    expect(createRelation).toHaveBeenCalledWith(expect.objectContaining({
        subjectPersonId: "ada", objectPersonId: "charles", validTo: "9999-12-31"
    }));
    expect(screen.getByLabelText("Valid to")).toHaveValue("open");

    reviseRelation.mockResolvedValueOnce({ id: relation.id, archiveId: "revised" });
    fireEvent.change(screen.getByLabelText("Valid to"), { target: { value: "date" } });
    fireEvent.change(screen.getByLabelText("End date (exclusive)"), { target: { value: "1839-01-01" } });
    fireEvent.click(screen.getByRole("button", { name: "Save relation" }));
    expect(await screen.findByText("No relations for this date.")).toBeInTheDocument();
    expect(reviseRelation).toHaveBeenCalledWith("marriage", expect.objectContaining({
        expectedArchiveId: "relation-version", validTo: "1839-01-01"
    }));

    fireEvent.change(validOn, { target: { value: "1810-01-01" } });
    expect(await screen.findByText("No profile for this date.")).toBeInTheDocument();
    expect(details).toHaveBeenLastCalledWith("ada", "1810-01-01");
    expect(screen.queryByText("Mathematician")).not.toBeInTheDocument();

    fireEvent.change(validOn, { target: { value: "1830-01-01" } });
    expect(await screen.findByText("London")).toBeInTheDocument();
    expect(screen.getByText("Profile applies from 1815-12-10 until 1835-01-01 (exclusive).")).toBeInTheDocument();
    expect(details).toHaveBeenLastCalledWith("ada", "1830-01-01");

    const versions = agent.People.versions as jest.MockedFunction<typeof agent.People.versions>;
    const record = agent.People.recordChange as jest.MockedFunction<typeof agent.People.recordChange>;
    const latest = { ...profile, archiveId: "latest", validFrom: "1840-01-01", city: "Paris" };
    const changeSource = { ...latest, latestPossibleBirthDate: "1840-01-02", earliestPossibleDeathDate: "1841-01-01" };
    versions.mockResolvedValueOnce([profile, changeSource]).mockResolvedValueOnce([{ ...changeSource, archiveId: "reloaded" }]);
    record.mockRejectedValueOnce({ isAxiosError: true, response: { status: 409 } })
        .mockResolvedValueOnce({ id: "ada", archiveId: "saved" });
    details.mockResolvedValueOnce({ ...latest, archiveId: "saved", city: "Berlin" });

    fireEvent.click(screen.getByRole("button", { name: "Record a change" }));
    const effective = await screen.findByLabelText("Effective from");
    expect(effective).toHaveAttribute("min", "1840-01-03");
    expect(effective).toHaveAttribute("max", "1841-01-01");
    expect(effective).toHaveValue("1841-01-01");
    expect(screen.getByLabelText("City")).toHaveValue("Paris");
    fireEvent.change(effective, { target: { value: "1840-01-02" } });
    expect(screen.getByRole("button", { name: "Save change" })).toBeDisabled();
    fireEvent.change(effective, { target: { value: "1841-01-02" } });
    expect(screen.getByRole("button", { name: "Save change" })).toBeDisabled();
    fireEvent.change(effective, { target: { value: "1840-12-31" } });
    expect(screen.getByRole("button", { name: "Save change" })).toBeDisabled();
    expect(record).not.toHaveBeenCalled();
    fireEvent.change(effective, { target: { value: "1841-01-01" } });
    fireEvent.change(screen.getByLabelText("City"), { target: { value: "Berlin" } });
    expect(screen.getByRole("button", { name: "Save change" })).toBeEnabled();
    fireEvent.click(screen.getByRole("button", { name: "Save change" }));

    expect(await screen.findByText(/latest profile changed/)).toBeInTheDocument();
    expect(screen.getByLabelText("City")).toHaveValue("Berlin");
    expect(record).toHaveBeenLastCalledWith("ada", expect.objectContaining({
        expectedArchiveId: "latest", validFrom: "1841-01-01", firstName: "Ada", city: "Berlin"
    }));
    expect(record.mock.calls[0][1]).not.toHaveProperty("latestPossibleBirthDate");

    fireEvent.click(screen.getByRole("button", { name: "Reload latest profile and discard draft" }));
    fireEvent.change(await screen.findByLabelText("Effective from"), { target: { value: "1841-01-01" } });
    fireEvent.change(screen.getByLabelText("City"), { target: { value: "Berlin" } });
    fireEvent.click(screen.getByRole("button", { name: "Save change" }));
    expect(await screen.findByText("Berlin")).toBeInTheDocument();
    expect(screen.getByLabelText("Valid on")).toHaveValue("1841-01-01");
    expect(record).toHaveBeenLastCalledWith("ada", expect.objectContaining({ expectedArchiveId: "reloaded" }));

    versions.mockResolvedValue([
        { ...profile, validTo: "1840-01-01" },
        { ...latest, validTo: "1841-01-01" },
        { ...latest, archiveId: "saved", validFrom: "1841-01-01", city: "Berlin" }
    ]);
    fireEvent.click(screen.getByRole("link", { name: "View lifeline" }));
    const rows = await screen.findAllByRole("row");
    expect(screen.getAllByRole("columnheader").slice(0, 2).map(cell => cell.textContent))
        .toEqual(["Valid from", "Valid to"]);
    expect(rows.slice(1).map(row => row.firstElementChild?.textContent))
        .toEqual(["1815-12-10", "1840-01-01", "1841-01-01"]);
    expect(rows[3].children[1]).toHaveTextContent("Open-ended");

    const correct = agent.People.correctHistory as jest.MockedFunction<typeof agent.People.correctHistory>;
    correct.mockResolvedValueOnce({ id: "ada", archiveId: "corrected" });
    fireEvent.click(screen.getByRole("button", { name: "Correct history starting 1840-01-01" }));
    const correctionStart = screen.getByLabelText("Valid from");
    expect(correctionStart).toHaveValue("1840-01-01");
    const correctionCity = screen.getByLabelText("City");
    fireEvent.change(correctionCity, { target: { value: "Berlin" } });
    expect(screen.getByText("This version would be adjacent to an identical profile.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Save correction" })).toBeDisabled();
    fireEvent.change(correctionCity, { target: { value: "Paris" } });
    const correctionEnd = screen.getByLabelText("Valid to (exclusive)");
    expect(correctionEnd).toHaveValue("1841-01-01");
    fireEvent.change(correctionEnd, { target: { value: "" } });
    expect(screen.getAllByText("Open-ended")).toHaveLength(2);
    fireEvent.change(correctionEnd, { target: { value: "1841-01-01" } });
    fireEvent.change(correctionStart, { target: { value: "1840-06-01" } });
    expect(screen.getByText(/leaves a gap: 1840-01-01 to 1840-06-01/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Save correction" })).toBeDisabled();
    fireEvent.change(correctionStart, { target: { value: "1839-01-01" } });
    expect(screen.getByText("Shortened")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Save correction" }));
    expect(await screen.findByText("History corrected.")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Dismiss success message" }));
    expect(screen.queryByText("History corrected.")).not.toBeInTheDocument();
    expect(correct).toHaveBeenCalledWith("ada", expect.objectContaining({
        sourceArchiveId: "latest", expectedArchiveIds: ["version-1", "latest", "saved"],
        validFrom: "1839-01-01", validTo: "1841-01-01"
    }));

    details.mockResolvedValueOnce({ ...latest, archiveId: "saved", city: "Berlin" });
    correct.mockResolvedValueOnce({ id: "ada", archiveId: "added" });
    fireEvent.click(await screen.findByRole("button", { name: "Add version" }));
    const newStart = screen.getByLabelText("Valid from");
    const newEnd = screen.getByLabelText("Valid to (exclusive)");
    expect(newStart).toHaveValue("");
    expect(newEnd).toHaveValue("");
    const useDates = screen.getByRole("button", { name: "Use these dates" });
    expect(useDates).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Copy details from"), { target: { value: "latest" } });
    expect(screen.getByLabelText("City")).toHaveValue("Paris");
    expect(newStart).toHaveValue("");
    expect(newEnd).toHaveValue("");
    fireEvent.change(screen.getByLabelText("City"), { target: { value: "Edited address" } });
    fireEvent.click(useDates);
    expect(newStart).toHaveValue("1840-01-01");
    expect(newEnd).toHaveValue("1841-01-01");
    expect(screen.getByLabelText("City")).toHaveValue("Edited address");
    fireEvent.change(newStart, { target: { value: "1800-01-01" } });
    fireEvent.change(newEnd, { target: { value: "1810-01-01" } });
    expect(screen.getByText(/leaves a gap: 1810-01-01 to 1815-12-10/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Save version" })).toBeDisabled();
    fireEvent.change(newEnd, { target: { value: "1815-12-10" } });
    expect(screen.getByText("Added")).toBeInTheDocument();
    expect(screen.getAllByText("Unchanged interval")).toHaveLength(3);
    fireEvent.change(screen.getByLabelText("Copy details from"), { target: { value: "version-1" } });
    expect(screen.getByText("This version would be adjacent to an identical profile.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Save version" })).toBeDisabled();
    fireEvent.change(screen.getByLabelText("City"), { target: { value: "Paris" } });
    expect(screen.getByText(/birth date must be within the first resulting version/)).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Latest possible birth date"), { target: { value: "1810-01-01" } });
    fireEvent.click(screen.getByRole("button", { name: "Save version" }));
    expect(await screen.findByText("Version added.")).toBeInTheDocument();
    expect(correct).toHaveBeenLastCalledWith("ada", expect.objectContaining({
        validFrom: "1800-01-01", validTo: "1815-12-10", city: "Paris", sourceArchiveId: undefined
    }));
    fireEvent.click(screen.getByRole("link", { name: "Back to person" }));
    expect(await screen.findByText("Berlin")).toBeInTheDocument();
    expect(screen.getByLabelText("Valid on")).toHaveValue("1841-01-01");

    fireEvent.click(screen.getByRole("link", { name: "View lifeline" }));
    details.mockResolvedValueOnce(profile);
    fireEvent.click(await screen.findByRole("link", { name: "View profile starting 1815-12-10" }));
    expect(await screen.findByRole("heading", { name: "Ada Lovelace" })).toBeInTheDocument();
    expect(screen.getByLabelText("Valid on")).toHaveValue("1815-12-10");

    const remove = agent.People.delete as jest.MockedFunction<typeof agent.People.delete>;
    const confirm = jest.spyOn(window, "confirm").mockReturnValueOnce(false).mockReturnValueOnce(true);
    remove.mockResolvedValueOnce(undefined);
    try {
        fireEvent.click(screen.getByRole("button", { name: "Delete person" }));
        expect(remove).not.toHaveBeenCalled();
        list.mockResolvedValueOnce(new PaginatedResult([], { ...pagination, totalItems: 0 }));
        fireEvent.click(screen.getByRole("button", { name: "Delete person" }));
        expect(await screen.findByText("No people found.")).toBeInTheDocument();
        expect(remove).toHaveBeenCalledWith("ada");
    } finally {
        confirm.mockRestore();
    }
    expect(screen.getByLabelText("Valid on")).toHaveValue("1840-01-01");
    expect(screen.getByLabelText("Name contains")).toHaveValue("Ada");
    expect(screen.getByLabelText("Newest first")).toBeChecked();
});

test("creates a person from the People list with optional validity dates", async () => {
    const list = agent.People.list as jest.MockedFunction<typeof agent.People.list>;
    const create = agent.People.create as jest.MockedFunction<typeof agent.People.create>;
    const page = { currentPage: 1, itemsPerPage: 25, totalItems: 1, totalPages: 1 };
    list.mockResolvedValueOnce(new PaginatedResult([], { ...page, totalItems: 0 }));
    list.mockResolvedValueOnce(new PaginatedResult([
        { id: "new", archiveId: "initial", firstName: "Grace", surname: "Hopper" }
    ], page));
    create.mockResolvedValueOnce({ id: "new" });

    render(
        <MemoryRouter initialEntries={["/people"]}>
            <Switch>
                <Route exact path="/people" component={PeopleDashboard} />
                <Route exact path="/people/new" component={CreatePersonForm} />
            </Switch>
        </MemoryRouter>
    );
    expect(await screen.findByText("No people found.")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("link", { name: "Create person" }));
    expect(screen.getByLabelText("Gender")).toBeInTheDocument();
    expect(screen.getByLabelText("Description")).toBeInTheDocument();
    expect(screen.queryByLabelText("City")).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Valid from")).not.toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("First name"), { target: { value: "Grace" } });
    fireEvent.click(screen.getByRole("button", { name: "Show more details" }));
    expect(screen.getByLabelText("City")).toBeInTheDocument();
    expect(screen.getByLabelText("Valid from")).toBeInTheDocument();
    expect(screen.getByLabelText("First name")).toHaveValue("Grace");
    expect(screen.queryByRole("button", { name: "Show more details" })).not.toBeInTheDocument();
    const birth = screen.getByLabelText("Latest possible birth date");
    const death = screen.getByLabelText("Earliest possible death date");
    const submit = screen.getByRole("button", { name: "Create person" });
    fireEvent.change(birth, { target: { value: "1900-01-01" } });
    expect(submit).toBeDisabled();
    fireEvent.change(birth, { target: { value: "" } });
    fireEvent.change(death, { target: { value: "1900-01-01" } });
    expect(submit).toBeDisabled();
    fireEvent.change(death, { target: { value: "" } });
    expect(submit).toBeEnabled();
    fireEvent.change(screen.getByLabelText("Surname"), { target: { value: "Hopper" } });
    fireEvent.click(screen.getByRole("button", { name: "Create person" }));
    expect(await screen.findByRole("link", { name: "Grace Hopper" })).toBeInTheDocument();
    const [request] = create.mock.calls[0];
    expect(request).toMatchObject({ firstName: "Grace", surname: "Hopper" });
    expect(request).not.toHaveProperty("validFrom");
    expect(request).not.toHaveProperty("validTo");
});

test("includes deceased people by name and opens their last profile with the list filters intact", async () => {
    const list = agent.People.list as jest.MockedFunction<typeof agent.People.list>;
    const details = agent.People.details as jest.MockedFunction<typeof agent.People.details>;
    const date = "1900-01-01";
    const deceased = { id: "ada", archiveId: "last", firstName: "Ada", surname: "Lovelace",
        validFrom: "1840-01-01", validTo: "1852-11-27" };
    const empty = new PaginatedResult([], { currentPage: 1, itemsPerPage: 25, totalItems: 0, totalPages: 0 });
    const result = new PaginatedResult([deceased], { currentPage: 1, itemsPerPage: 25, totalItems: 1, totalPages: 1 });
    list.mockResolvedValueOnce(empty).mockResolvedValueOnce(result).mockResolvedValueOnce(result);
    details.mockResolvedValueOnce(null);
    const versions = agent.People.versions as jest.MockedFunction<typeof agent.People.versions>;
    const lastProfile = { ...deceased, latestPossibleBirthDate: deceased.validFrom,
        earliestPossibleDeathDate: deceased.validTo } as Awaited<ReturnType<typeof agent.People.versions>>[number];
    versions.mockResolvedValueOnce([lastProfile]);

    render(
        <MemoryRouter initialEntries={[`/people?validOn=${date}`]}>
            <Switch>
                <Route exact path="/people" component={PeopleDashboard} />
                <Route exact path="/people/:id" component={PersonDetails} />
            </Switch>
        </MemoryRouter>
    );
    expect(await screen.findByText("No people found.")).toBeInTheDocument();
    expect(screen.getByLabelText("Include dead")).not.toBeChecked();
    fireEvent.change(screen.getByLabelText("Name contains"), { target: { value: "Ada Lovelace" } });
    fireEvent.click(screen.getByLabelText("Include dead"));
    fireEvent.click(screen.getByRole("button", { name: "Search" }));
    const person = await screen.findByRole("link", { name: "Ada Lovelace Deceased" });
    expect(screen.getByRole("img", { name: "Deceased" })).toBeInTheDocument();
    const params = list.mock.calls[list.mock.calls.length - 1][0];
    expect(params.get("validOn")).toBe(date);
    expect(params.get("fullName")).toBe("Ada Lovelace");
    expect(params.get("includeDead")).toBe("true");

    fireEvent.click(person);
    expect(await screen.findByRole("heading", { name: "Ada Lovelace" })).toBeInTheDocument();
    expect(details).toHaveBeenLastCalledWith("ada", date);
    expect(screen.getByLabelText("Valid on")).toHaveValue(date);
    expect(screen.getByText("The person was already deceased on the selected date. Showing their last recorded profile.")).toBeVisible();
    expect(screen.getByRole("row", { name: "Date of death 1852-11-27" })).toBeVisible();
    expect(screen.queryByText("Age")).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("link", { name: "Back to People" }));
    expect(await screen.findByRole("link", { name: "Ada Lovelace Deceased" })).toBeInTheDocument();
    expect(screen.getByLabelText("Valid on")).toHaveValue(date);
    expect(screen.getByLabelText("Include dead")).toBeChecked();
    expect(screen.getByLabelText("Name contains")).toHaveValue("Ada Lovelace");
});

test("carries the timeline into read-only historical profiles, relations, and lifelines", async () => {
    const list = agent.People.list as jest.MockedFunction<typeof agent.People.list>;
    const details = agent.People.details as jest.MockedFunction<typeof agent.People.details>;
    const relations = agent.People.relations as jest.MockedFunction<typeof agent.People.relations>;
    const versions = agent.People.versions as jest.MockedFunction<typeof agent.People.versions>;
    const validOn = "2001-06-07";
    const localDate = "2021-08-09T14:15:16";
    const instant = new Date(localDate).toISOString();
    const profile = { id: "ada", archiveId: "snapshot-version", firstName: "Ada", surname: "Lovelace",
        latestPossibleBirthDate: "1980-06-08", earliestPossibleDeathDate: "2010-01-01",
        validFrom: "1990-01-01", validTo: "2005-01-01" };
    const people = new PaginatedResult([{ ...profile, validTo: "9999-12-31" }], { currentPage: 1, itemsPerPage: 25, totalItems: 1, totalPages: 1 });
    list.mockResolvedValue(people);
    details.mockResolvedValue(profile as Awaited<ReturnType<typeof agent.People.details>>);
    const selected = profile as Awaited<ReturnType<typeof agent.People.versions>>[number];
    versions.mockResolvedValue([
        { ...selected, archiveId: "first", validFrom: "1980-06-08", validTo: "1990-01-01" },
        selected,
        { ...selected, archiveId: "last", validFrom: "2005-01-01", validTo: "2010-01-01" }
    ]);
    relations.mockResolvedValueOnce(new PaginatedResult([{
        id: "relation", archiveId: "assertion", subjectPersonId: "ada", objectPersonId: "other",
        description: "was married to", validFrom: null, validTo: "2001-06-07", subjectName: "Ada Lovelace", objectName: "Grace Hopper"
    }], { currentPage: 1, itemsPerPage: 25, totalItems: 1, totalPages: 1 }));

    render(
        <MemoryRouter initialEntries={["/people"]}>
            <Switch>
                <Route exact path="/people" component={PeopleDashboard} />
                <Route exact path="/people/:id" component={PersonDetails} />
                <Route exact path="/people/:id/lifeline" component={PersonLifeline} />
            </Switch>
        </MemoryRouter>
    );
    expect(await screen.findByRole("link", { name: "Ada Lovelace" })).toBeVisible();
    expect(screen.getByRole("heading", { name: "Bitemporal view" })).toBeVisible();
    expect(screen.getByLabelText("Known at")).toHaveValue("current");
    fireEvent.change(screen.getByLabelText("Valid on"), { target: { value: validOn } });
    fireEvent.change(screen.getByLabelText("Known at"), { target: { value: "historical" } });
    fireEvent.change(screen.getByLabelText("Known at date and time (local)"), { target: { value: localDate } });
    fireEvent.click(screen.getByRole("button", { name: "Search" }));
    const person = await screen.findByRole("link", { name: "Ada Lovelace" });
    expect(list.mock.calls[list.mock.calls.length - 1][0].get("knownAt")).toBe(instant);
    expect(screen.queryByRole("link", { name: "Create person" })).not.toBeInTheDocument();

    fireEvent.click(person);
    expect(await screen.findByRole("heading", { name: "Ada Lovelace" })).toBeVisible();
    expect(details).toHaveBeenLastCalledWith("ada", validOn, instant);
    expect(await screen.findByText("Date of birth")).toBeVisible();
    expect(screen.queryByText("Date of death")).not.toBeInTheDocument();
    expect(screen.queryByText("Earliest possible death date")).not.toBeInTheDocument();
    expect(screen.getByRole("row", { name: "Age 20" })).toBeVisible();
    expect(await screen.findByRole("link", { name: "Grace Hopper" })).toHaveAttribute("href", expect.stringContaining("knownAt="));
    expect(relations).toHaveBeenLastCalledWith("ada", validOn, instant, 1);
    expect(screen.getByText("Ended · Valid to 2001-06-07")).toBeVisible();
    for (const action of ["Record a change", "Delete person", "Add relation", "Edit", "Delete"]) {
        expect(screen.queryByRole("button", { name: action })).not.toBeInTheDocument();
    }

    fireEvent.change(screen.getByLabelText("Valid on"), { target: { value: "2001-06-08" } });
    expect(await screen.findByRole("row", { name: "Age 21" })).toBeVisible();

    fireEvent.click(screen.getByRole("link", { name: "View lifeline" }));
    expect(await screen.findByRole("link", { name: "View profile starting 1990-01-01" })).toBeVisible();
    expect(versions).toHaveBeenLastCalledWith("ada", instant);
    expect(screen.queryByRole("button", { name: "Add version" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Correct history/ })).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole("link", { name: "Back to person" }));
    fireEvent.click(screen.getByRole("link", { name: "Back to People" }));
    expect(await screen.findByRole("link", { name: "Ada Lovelace" })).toBeVisible();
    expect(screen.getByLabelText("Valid on")).toHaveValue(validOn);
    expect(screen.getByLabelText("Known at")).toHaveValue("historical");
    const restoredTime = screen.getByLabelText("Known at date and time (local)") as HTMLInputElement;
    expect(new Date(restoredTime.value).toISOString()).toBe(instant);
});

test("preserves the People list date and filters after creating a deceased person", async () => {
    const list = agent.People.list as jest.MockedFunction<typeof agent.People.list>;
    const create = agent.People.create as jest.MockedFunction<typeof agent.People.create>;
    list.mockResolvedValueOnce(new PaginatedResult([], {
        currentPage: 1, itemsPerPage: 25, totalItems: 0, totalPages: 0
    }));
    create.mockResolvedValueOnce({ id: "deceased" });
    render(
        <MemoryRouter initialEntries={["/people/new?validOn=2020-06-01&includeDead=true&fullName=Ole"]}>
            <Switch>
                <Route exact path="/people" component={PeopleDashboard} />
                <Route exact path="/people/new" component={CreatePersonForm} />
            </Switch>
        </MemoryRouter>
    );

    fireEvent.click(screen.getByRole("button", { name: "Show more details" }));
    fireEvent.change(screen.getByLabelText("Valid from"), { target: { value: "1944-07-15" } });
    fireEvent.change(screen.getByLabelText("Valid to (exclusive)"), { target: { value: "2017-12-21" } });
    fireEvent.click(screen.getByRole("button", { name: "Create person" }));

    expect(await screen.findByText("No people found.")).toBeVisible();
    expect(screen.getByLabelText("Valid on")).toHaveValue("2020-06-01");
    expect(screen.getByLabelText("Include dead")).toBeChecked();
    expect(screen.getByLabelText("Name contains")).toHaveValue("Ole");
});
