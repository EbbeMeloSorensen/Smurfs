import React from "react";
import { Form } from "semantic-ui-react";
import { limits } from "./captureDate";

const kinds = [
    ["any", "All photos"], ["dated", "Has a date"], ["unknown", "Unknown date"],
    ["approximate", "Approximate"], ["year", "Year"], ["month", "Month and year"],
    ["day", "Day without time"], ["timestamp", "Date and camera time"], ["range", "Date range"]
];

export function readCapture(params: URLSearchParams) {
    return {
        kind: params.get("captureKind") ?? "any",
        match: params.get("captureMatch") ?? "possible",
        from: params.get("captureFrom") ?? "",
        to: params.get("captureTo") ?? ""
    };
}

type Filter = ReturnType<typeof readCapture>;

function day(input: string, end: boolean) {
    const value = input.trim();
    if (!value) return "";
    return limits(value, value.length === 4 ? "Year" : value.length === 7 ? "Month" : "Day")?.[end ? 1 : 0];
}

export function captureQuery(filter: Filter) {
    const { kind, match } = filter;
    const from = day(filter.from, false);
    const to = day(filter.to, true);
    const params = new URLSearchParams();
    let error = "";
    if (!kinds.some(([value]) => value === kind) || !["possible", "definite"].includes(match))
        error = "Invalid capture filter. Clear the date filters to start again.";
    else if (from === undefined || to === undefined)
        error = "Enter a valid year, month or day using YYYY, YYYY-MM or YYYY-MM-DD.";
    else if (from && to && from > to)
        error = "The end must be on or after the start.";
    else if (kind === "unknown" && (from || to))
        error = "Clear the date filters before searching for unknown dates.";

    if (kind !== "any") params.set("captureKind", kind);
    if (from) params.set("captureFrom", from);
    if (to) params.set("captureTo", to);
    if ((from || to) && match === "definite") params.set("captureMatch", match);
    return { params, error };
}

interface Props {
    value: Filter;
    change: (filter: Filter) => void;
}

export default function CaptureFilter({ value, change }: Props) {
    const { error } = captureQuery(value);
    const empty = readCapture(new URLSearchParams());
    return <>
        <Form.Field>
            <label htmlFor="capture-kind">Capture date</label>
            <select id="capture-kind" value={value.kind} onChange={event => {
                const kind = event.target.value;
                change({ ...(kind === "unknown" ? empty : value), kind });
            }}>
                {kinds.map(([key, label]) => <option key={key} value={key}>{label}</option>)}
            </select>
        </Form.Field>
        {value.kind !== "unknown" && <>
            <p id="capture-help">Use YYYY, YYYY-MM or YYYY-MM-DD. Leave either end blank for an open period.</p>
            <Form.Group widths="equal">
                {(["from", "to"] as const).map(key => <Form.Field key={key}>
                    <label htmlFor={"capture-" + key}>{key === "from" ? "Captured from" : "Captured through"}</label>
                    <input id={"capture-" + key} aria-describedby="capture-help" value={value[key]}
                        placeholder="YYYY-MM-DD" onChange={event => change({ ...value, [key]: event.target.value })} />
                </Form.Field>)}
            </Form.Group>
            <Form.Field>
                <label htmlFor="capture-match">Match dates</label>
                <select id="capture-match" value={value.match}
                    onChange={event => change({ ...value, match: event.target.value })}>
                    <option value="possible">Possibly in period</option>
                    <option value="definite">Definitely in period</option>
                </select>
            </Form.Field>
            <p>{value.match === "possible"
                ? "Any overlap counts. An estimate without limits can match any period."
                : "All possible capture days must fall within the period."}</p>
        </>}
        {error && <p role="alert">{error}</p>}
        <Form.Field>
            <button type="button" className="ui basic small button" onClick={() => change(empty)}>Clear date filters</button>
        </Form.Field>
    </>;
}
