import { CaptureDate, PhotoContent } from "../../app/models/photo";

export type DateMode = CaptureDate["precision"] | "Unknown" | "Timestamp";
export interface CalendarDraft {
    mode?: DateMode;
    approximate?: boolean;
    period?: string;
    earliest?: string;
    latest?: string;
}

export type CalendarErrors = Partial<Record<"period" | "earliest" | "latest", string>>;

const months = ["January", "February", "March", "April", "May", "June", "July", "August",
    "September", "October", "November", "December"];

function nominal(date: CaptureDate) {
    return [date.nominalYear, date.nominalMonth, date.nominalDay]
        .filter(n => n != null).map((n, i) => String(n).padStart(i ? 2 : 4, "0")).join("-");
}

function periodText(value: string) {
    const [year, month, day] = value.split("-");
    if (!month) return year;
    return (day ? Number(day) + " " : "") + months[Number(month) - 1] + " " + year;
}

function boundsText(date: CaptureDate) {
    const { earliestDate: first, latestDate: last } = date;
    if (first && last) return periodText(first) + " – " + periodText(last);
    if (first) return "On or after " + periodText(first);
    if (last) return "On or before " + periodText(last);
    return "";
}

export function calendarDraft(photo: PhotoContent): CalendarDraft {
    const date = photo.captureDate;
    if (!date) return { mode: photo.dateTaken ? "Timestamp" : "Unknown" };
    const approximate = date.nominalYear != null;
    const mode = date.precision;
    const size = mode === "Year" ? 4 : mode === "Month" ? 7 : 10;
    return {
        mode, approximate,
        period: approximate ? nominal(date) : mode === "Range" ? "" : date.earliestDate?.slice(0, size),
        earliest: approximate || mode === "Range" ? date.earliestDate ?? "" : "",
        latest: approximate || mode === "Range" ? date.latestDate ?? "" : ""
    };
}

export function captureText(photo: PhotoContent) {
    const date = photo.captureDate;
    if (!date) return photo.dateTaken?.replace("T", " ") || "Unknown";
    if (date.precision === "Range") return boundsText(date);
    const value = periodText(calendarDraft(photo).period!);
    if (date.nominalYear == null) return value;
    const bounds = boundsText(date);
    return "Circa " + value + (bounds ? " (" + bounds + ")" : "");
}

export const formats = { Year: "YYYY", Month: "YYYY-MM", Day: "YYYY-MM-DD" };

export function limits(value: string, precision: keyof typeof formats) {
    if (!/^\d{4}(-\d{2}){0,2}$/.test(value) || value.length !== formats[precision].length) return null;
    const [year, month, day] = value.split("-").map(Number);
    if (!year) return null;
    if (precision === "Year") return [value + "-01-01", value + "-12-31"];
    if (month < 1 || month > 12) return null;
    // Use the proleptic Gregorian calendar without browser time zone or two-digit year conversion.
    const leap = year % 4 === 0 && (year % 100 !== 0 || year % 400 === 0);
    const days = [31, leap ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31][month - 1];
    if (precision === "Month") return [value + "-01", value + "-" + days];
    return day >= 1 && day <= days ? [value, value] : null;
}

export function parseCalendar(draft: CalendarDraft, errors: CalendarErrors): CaptureDate | null {
    const precision = draft.mode;
    if (!precision || precision === "Unknown" || precision === "Timestamp") return null;
    const date: CaptureDate = {
        precision, earliestDate: null, latestDate: null, nominalYear: null, nominalMonth: null, nominalDay: null
    };
    const period = draft.period?.trim() ?? "";
    const bounds = precision === "Range" ? null : limits(period, precision);
    if (precision !== "Range") {
        if (!bounds) errors.period = "Enter a valid calendar value as " + formats[precision] + ".";
        else if (!draft.approximate) return { ...date, earliestDate: bounds[0], latestDate: bounds[1] };
        else {
            const [year, month, day] = period.split("-").map(Number);
            date.nominalYear = year;
            date.nominalMonth = month ?? null;
            date.nominalDay = day ?? null;
        }
    }

    const first = draft.earliest?.trim() || null;
    const last = draft.latest?.trim() || null;
    if (first && !limits(first, "Day")) errors.earliest = "Enter a valid date as YYYY-MM-DD.";
    if (last && !limits(last, "Day")) errors.latest = "Enter a valid date as YYYY-MM-DD.";
    if (!errors.earliest && !errors.latest) {
        if (precision === "Range" && !first && !last) errors.earliest = "Enter at least one boundary.";
        else if (first && last && first > last) errors.latest = "The latest date must be on or after the earliest.";
        else if (bounds) {
            if (first && first > bounds[0]) errors.earliest = "Use " + bounds[0] + " or earlier to include the estimate.";
            if (last && last < bounds[1]) errors.latest = "Use " + bounds[1] + " or later to include the estimate.";
        }
    }
    return Object.keys(errors).length ? null : { ...date, earliestDate: first, latestDate: last };
}

export function sameCalendar(a?: CaptureDate | null, b?: CaptureDate | null) {
    return a?.precision === b?.precision && a?.earliestDate === b?.earliestDate && a?.latestDate === b?.latestDate &&
        a?.nominalYear === b?.nominalYear && a?.nominalMonth === b?.nominalMonth && a?.nominalDay === b?.nominalDay;
}
