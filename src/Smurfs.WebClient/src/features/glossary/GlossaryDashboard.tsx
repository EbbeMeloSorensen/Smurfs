import React from "react";
import { List } from "semantic-ui-react";
import agent from "../../app/api/agent";
import EncyclopediaList from "../EncyclopediaList";

export default function GlossaryDashboard() {
    return <EncyclopediaList title="Glossary" path="/glossary" noun="term" list={agent.Terms.list}
        preview={term => <>
            {term.category && <List.Description className="glossary-preview">
                <strong>Category</strong> {term.category}
            </List.Description>}
            {term.description && <List.Description className="glossary-preview">
                {term.description}
            </List.Description>}
            {term.source && <List.Description className="glossary-preview">
                <strong>Source</strong> {term.source}
            </List.Description>}
        </>} />;
}
