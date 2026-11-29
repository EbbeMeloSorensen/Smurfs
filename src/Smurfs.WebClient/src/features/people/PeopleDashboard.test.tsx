import React from "react";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import agent from "../../app/api/agent";
import { PaginatedResult } from "../../app/models/pagination";
import PeopleDashboard from "./PeopleDashboard";

jest.mock("../../app/api/agent", () => ({
    __esModule: true,
    default: { People: { list: jest.fn() } }
}));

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

    render(<PeopleDashboard />);
    expect(await screen.findByText("Grace Hopper")).toBeInTheDocument();
    expect(screen.getByText("No profile for this date")).toBeInTheDocument();
    expect(list.mock.calls[0][0].get("sorting")).toBe("name");

    fireEvent.change(screen.getByLabelText("Name contains"), { target: { value: "  Ada Lovelace  " } });
    fireEvent.click(screen.getByLabelText("Newest first"));
    fireEvent.click(screen.getByRole("button", { name: "Search" }));

    await waitFor(() => expect(list).toHaveBeenCalledTimes(2));
    const params = list.mock.calls[1][0];
    expect(params.get("fullName")).toBe("Ada Lovelace");
    expect(params.get("pageNumber")).toBe("1");
    expect(params.get("sorting")).toBe("created");
    expect(await screen.findByText("Ada Lovelace")).toBeInTheDocument();
    expect(screen.queryByText("Grace Hopper")).not.toBeInTheDocument();
});
