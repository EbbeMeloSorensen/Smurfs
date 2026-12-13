import React from "react";
import { Form } from "semantic-ui-react";
import { PersonProfile, PersonVersion } from "../../app/models/person";

export const profileFields = [
    ["firstName", "First name"], ["surname", "Surname"], ["nickname", "Nickname"],
    ["category", "Category"], ["description", "Description"], ["streetAddress", "Street address"],
    ["postalCode", "Postal code"], ["city", "City"], ["country", "Country"],
    ["phoneNumber", "Phone number"], ["emailAddress", "Email address"],
    ["latestPossibleBirthDate", "Latest possible birth date"],
    ["earliestPossibleDeathDate", "Earliest possible death date"]
] as const;

export function profileFrom(version?: PersonVersion) {
    return {
        ...Object.fromEntries(profileFields.map(([key]) => [key, version?.[key] ?? null])) as Pick<PersonVersion, typeof profileFields[number][0]>,
        gender: version?.gender ?? null
    };
}

export default function PersonProfileFields({ profile, disabled, onChange, brief = false }: {
    profile: PersonProfile;
    disabled: boolean;
    brief?: boolean;
    onChange: (changes: Partial<PersonProfile>) => void;
}) {
    return (
        <>
            {profileFields.filter(([key]) => !brief ||
                key === "firstName" || key === "surname" || key === "description").map(([key, label]) => {
                const isDate = key === "latestPossibleBirthDate" || key === "earliestPossibleDeathDate";
                const props = { id: key, label, disabled, value: profile[key] ?? "",
                    onChange: (_: React.SyntheticEvent, data: { value?: string | number }) =>
                        onChange({ [key]: data.value || null }) };
                return key === "description" ? <Form.TextArea key={key} {...props} /> :
                    <Form.Input key={key} {...props} type={isDate ? "date" : "text"}
                        min={isDate ? "0001-01-01" : undefined} max={isDate ? "9999-12-31" : undefined} />;
            })}
            <Form.Field>
                <label htmlFor="person-gender">Gender</label>
                <select id="person-gender" value={profile.gender ?? ""} disabled={disabled}
                    onChange={event => onChange({ gender: (event.target.value || null) as PersonVersion["gender"] })}>
                    <option value="">Unknown</option>
                    <option value="Male">Male</option>
                    <option value="Female">Female</option>
                    <option value="Other">Other</option>
                </select>
            </Form.Field>
        </>
    );
}
