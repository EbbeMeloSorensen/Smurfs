import React from "react";
import { List } from "semantic-ui-react";
import agent from "../../app/api/agent";
import EncyclopediaList from "../EncyclopediaList";

export default function GlossaryDashboard() {
    return <EncyclopediaList title="Glossary" path="/glossary" noun="term" list={agent.Terms.list}
        preview={term => term.description && <List.Description className="glossary-preview">
            {term.description}
        </List.Description>} />;
}
