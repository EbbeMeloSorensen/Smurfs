import { Photo, PhotoContent } from "../../app/models/photo";

import { CalendarDraft, CalendarErrors, calendarDraft, parseCalendar, sameCalendar } from "./captureDate";

type Key = Exclude<keyof PhotoContent, "captureDate">;
export type Draft = Partial<Record<Key, string>> & CalendarDraft;
export type Errors = Partial<Record<Key, string>> & CalendarErrors;

interface Field {
    key: Key;
    label: string;
    hint?: string;
    range?: [number, number];
    integer?: boolean;
}

export const groups: { heading: string; fields: Field[] }[] = [
    { heading: "Photo", fields: [
        { key: "filePath", label: "File path", hint: "photos/harbour.jpg" },
        { key: "title", label: "Title" },
        { key: "description", label: "Description" },
        { key: "category", label: "Category" },
        { key: "source", label: "Source" },
        { key: "photographer", label: "Photographer" },
        { key: "copyright", label: "Copyright" }
    ] },
    { heading: "Capture", fields: [
        { key: "dateTaken", label: "Date taken", hint: "YYYY-MM-DD HH:mm:ss (camera time)" },
        { key: "utcOffset", label: "UTC offset", hint: "+01:00 or -03:30" },
        { key: "dateTakenEvidence", label: "Dating evidence", hint: "What supports this date or estimate?" },
        { key: "cameraMake", label: "Camera make" },
        { key: "cameraModel", label: "Camera model" }
    ] },
    { heading: "Location", fields: [
        { key: "latitude", label: "Latitude", range: [-90, 90] },
        { key: "longitude", label: "Longitude", range: [-180, 180] },
        { key: "altitude", label: "Altitude (m)", range: [-Infinity, Infinity] }
    ] },
    { heading: "Image and file", fields: [
        { key: "width", label: "Width (pixels)", range: [1, 2147483647], integer: true },
        { key: "height", label: "Height (pixels)", range: [1, 2147483647], integer: true },
        { key: "orientation", label: "EXIF orientation", range: [1, 8], integer: true },
        { key: "fileSize", label: "File size (bytes)", range: [0, Number.MAX_SAFE_INTEGER], integer: true },
        { key: "fileType", label: "File type" },
        { key: "fileHash", label: "File hash (SHA-256)" }
    ] }
];

const fields = groups.flatMap(group => group.fields);

export function draftFrom(photo: PhotoContent) {
    const draft: Draft = { ...calendarDraft(photo), desiredSubfolder: photo.desiredSubfolder ?? "" };
    for (const { key } of fields) draft[key] = String(photo[key] ?? "");
    return draft;
}

function cameraTime(value: string) {
    const normalized = value.replace(" ", "T");
    if (!/^\d{4}-\d\d-\d\dT([01]\d|2[0-3]):[0-5]\d(:[0-5]\d(\.\d{1,7})?)?$/.test(normalized)) return null;
    const day = normalized.slice(0, 10);
    const date = new Date(day + "T00:00:00Z");
    if (day.startsWith("0000") || !Number.isFinite(date.getTime()) || date.toISOString().slice(0, 10) !== day) return null;
    return normalized.length === 16 ? normalized + ":00" : normalized;
}

function offset(value: string) {
    const match = /^([+-]?)(0\d|1[0-4]):([0-5]\d)(:[0-5]\d(?:\.\d{1,7})?)?$/.exec(value);
    if (!match || (match[2] === "14" && /[1-9]/.test(value.slice(value.indexOf(":"))))) return null;
    return value.replace(/^\+/, "") + (match[4] ? "" : ":00");
}

export function proposedFolder(content: PhotoContent) {
    const first = content.captureDate?.earliestDate?.slice(0, 4);
    const last = content.captureDate?.latestDate?.slice(0, 4);
    const year = content.dateTaken?.slice(0, 4) || (first && first === last ? first : "UnknownYear");
    return "Originals/" + year + (content.desiredSubfolder ? "/" + content.desiredSubfolder : "");
}

function validFolder(name: string) {
    const stem = name.split(".")[0].trimEnd();
    return name.length <= 255 && name === name.trim() && !name.endsWith(".") &&
        !/[\\/:*?"<>|]/.test(name) && !Array.from(name, c => c.charCodeAt(0)).some(code => code < 32 || (code >= 127 && code <= 159)) &&
        !/^(con|prn|aux|nul|conin\$|conout\$|(?:com|lpt)[0-9¹²³])$/i.test(stem);
}

export function parseDraft(draft: Draft, photo?: Photo) {
    const errors: Errors = {};
    const captureDate = parseCalendar(draft, errors);
    const values: Partial<Record<Key, string | number | null>> = {};
    for (const { key, label, range, integer } of fields) {
        const raw = key === "dateTaken" && draft.mode !== "Timestamp" ? "" : draft[key] ?? "";
        const text = raw.trim();
        if (key === "filePath") {
            values[key] = text;
        } else if (!raw && !(key === "dateTaken" && draft.mode === "Timestamp")) {
            values[key] = null;
        } else if (range) {
            const decimal = text.replace(",", ".");
            const n = /^[+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?$/.test(decimal) ? Number(decimal) : NaN;
            if (!Number.isFinite(n) || (integer && !Number.isSafeInteger(n)) || n < range[0] || n > range[1]) {
                errors[key] = key === "altitude" ? "Enter a number in metres." :
                    "Enter " + (integer ? "a whole number" : "a number") + " between " + range[0] + " and " + range[1] + ".";
            }
            values[key] = n;
        } else if (key === "dateTaken") {
            values[key] = cameraTime(text);
            if (!values[key]) errors[key] = "Enter local camera time as YYYY-MM-DD HH:mm:ss.";
        } else if (key === "utcOffset") {
            values[key] = offset(text);
            if (!values[key]) errors[key] = "Enter an offset from -14:00 to +14:00.";
        } else {
            if (key === "fileHash" && !/^[a-f0-9]{64}$/i.test(raw)) errors[key] = label + " requires 64 hexadecimal characters.";
            values[key] = raw;
        }
    }

    const folder = draft.desiredSubfolder || null;
    if (photo?.photoAssetId) {
        if (folder && !validFolder(folder)) errors.desiredSubfolder = "Enter one valid folder name without a path, outer spaces or a trailing dot.";
        values.desiredSubfolder = folder;
    }
    const unchanged = photo && (!photo.photoAssetId || folder === (photo.desiredSubfolder ?? null)) &&
        sameCalendar(captureDate, photo.captureDate) && fields.every(({ key }) => values[key] === (photo[key] ?? null));
    const valid = !!values.filePath && !Object.keys(errors).length && !unchanged;
    return { content: { ...values, captureDate } as PhotoContent, errors, valid };
}
