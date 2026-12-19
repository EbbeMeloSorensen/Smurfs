import React from "react";
import agent from "../../app/api/agent";
import EncyclopediaList from "../EncyclopediaList";

export default function GlossaryDashboard() {
    return <EncyclopediaList title="Glossary" path="/glossary" noun="term" list={agent.Terms.list} />;
}
