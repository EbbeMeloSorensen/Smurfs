import React from "react";
import { Form } from "semantic-ui-react";
import { DateMode, formats } from "./captureDate";
import { Draft, Errors } from "./photoFields";

interface Props {
    draft: Draft;
    errors: Errors;
    busy: boolean;
    setDraft: (draft: Draft) => void;
}

export default function CaptureFields({ draft, errors, busy, setDraft }: Props) {
    const mode = draft.mode ?? "Unknown";
    const period = mode === "Year" || mode === "Month" || mode === "Day" ? mode : null;
    const showBounds = mode === "Range" || (period && draft.approximate);

    function changeMode(next: DateMode) {
        setDraft({
            ...draft, mode: next, approximate: false, period: "", earliest: "", latest: "",
            dateTaken: "", utcOffset: mode === "Timestamp" ? "" : draft.utcOffset
        });
    }

    function field(key: "period" | "earliest" | "latest", label: string, format: string) {
        const id = "photo-" + key;
        return <Form.Field error={!!errors[key]}>
            <label htmlFor={id}>{label}</label>
            <div>
                <input id={id} type="text" disabled={busy} value={draft[key] ?? ""} placeholder={format}
                    aria-invalid={!!errors[key]} aria-describedby={errors[key] ? id + "-error" : undefined}
                    onChange={event => setDraft({ ...draft, [key]: event.target.value })} />
                {errors[key] && <p id={id + "-error"} role="alert">{errors[key]}</p>}
            </div>
        </Form.Field>;
    }

    return <>
        <Form.Field>
            <label htmlFor="photo-precision">Date precision</label>
            <select id="photo-precision" disabled={busy} value={mode}
                onChange={event => changeMode(event.target.value as DateMode)}>
                <option value="Unknown">Unknown</option>
                <option value="Year">Year</option>
                <option value="Month">Month and year</option>
                <option value="Day">Day without time</option>
                <option value="Timestamp">Date and camera time</option>
                <option value="Range">Date range</option>
            </select>
        </Form.Field>
        {period && <>
            {field("period", period === "Day" ? "Capture day" : "Capture " + period.toLowerCase(), formats[period])}
            <Form.Field>
                <label htmlFor="photo-estimate">Approximate</label>
                <div>
                    <input type="checkbox" id="photo-estimate" disabled={busy} checked={!!draft.approximate}
                        onChange={event => setDraft({ ...draft, approximate: event.target.checked })} />
                    {" "}This is an estimate
                </div>
            </Form.Field>
        </>}
        {showBounds && <>
            <Form.Field>
                <strong>Possible dates</strong>
                <div>{mode === "Range"
                    ? "Include both endpoints or leave one blank for an open range."
                    : "Optional limits must include the whole estimate. Leave both blank if the limits are unknown."}
                    {" "}Both boundaries are inclusive.</div>
            </Form.Field>
            {field("earliest", "Earliest possible date", "YYYY-MM-DD")}
            {field("latest", "Latest possible date", "YYYY-MM-DD")}
        </>}
    </>;
}
