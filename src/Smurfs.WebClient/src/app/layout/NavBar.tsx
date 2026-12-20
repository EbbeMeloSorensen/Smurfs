import { observer } from "mobx-react-lite";
import React from "react";
import { NavLink } from "react-router-dom";
import { Container, Menu, Dropdown } from "semantic-ui-react";
import { useStore } from "../stores/store";

export default observer(function NavBar() {
    const {
        userStore: { user, logout },
    } = useStore();
    return (
        <Menu inverted fixed="top">
            <Container>
                <Menu.Item as={NavLink} to="/" exact header>
                    <img
                        src="/assets/logo.png"
                        alt="logo"
                        style={{ marginRight: "10px" }}
                    />
                    Smurfs
                </Menu.Item>
                <Menu.Item as={NavLink} to="/smurfs" name="Smurf Overview" />
                <Menu.Item as={NavLink} to="/people" name="People" />
                <Menu.Item as={NavLink} to="/glossary" name="Glossary" />
                <Menu.Item as={NavLink} to="/places" name="Places" />
                <Menu.Item as={NavLink} to="/photos" name="Photos" />
                <Menu.Item as={NavLink} to="/map" name="Map" />
                <Menu.Item as={NavLink} to="/data-tools" name="Data tools" />
                <Menu.Item position="right">
                    <Dropdown pointing="top left" text={user?.displayName}>
                        <Dropdown.Menu>
                            <Dropdown.Item
                                onClick={logout}
                                text="Logout"
                                icon="power"
                            />
                        </Dropdown.Menu>
                    </Dropdown>
                </Menu.Item>
            </Container>
        </Menu>
    );
});
