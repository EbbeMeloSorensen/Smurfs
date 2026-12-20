import React, { useEffect } from 'react';
import { Container } from 'semantic-ui-react';
import NavBar from './NavBar';
import GlossaryDashboard from '../../features/glossary/GlossaryDashboard';
import TermDetails from '../../features/glossary/TermDetails';
import PlacesDashboard from '../../features/places/PlacesDashboard';
import PlaceDetails from '../../features/places/PlaceDetails';
import MapDashboard from '../../features/map/MapDashboard';
import PhotosDashboard from '../../features/photos/PhotosDashboard';
import PhotoDetails from '../../features/photos/PhotoDetails';
import CreatePersonForm from '../../features/people/CreatePersonForm';
import EncyclopediaData from '../../features/people/EncyclopediaData';
import PeopleDashboard from '../../features/people/PeopleDashboard';
import PersonDetails from '../../features/people/PersonDetails';
import PersonLifeline from '../../features/people/PersonLifeline';
import SmurfDashboard from '../../features/smurfs/dashboard/SmurfDashboard';
import { observer } from 'mobx-react-lite';
import { Redirect, Route, Switch, useLocation } from 'react-router-dom';
import HomePage from '../../features/home/HomePage';
import SmurfForm from '../../features/smurfs/form/SmurfForm';
import SmurfDetails from '../../features/smurfs/details/SmurfDetails';
import { ToastContainer } from 'react-toastify';
import NotFound from '../../features/errors/NotFound';
import ServerError from '../../features/errors/ServerError';
import { useStore } from '../stores/store';
import LoadingComponent from './LoadingComponents';
import ModalContainer from '../common/modals/ModalContainer';
import PrivateRoute from './PrivateRoute';

function App() {
  const location = useLocation();
  const {commonStore, userStore} = useStore();

  useEffect(() => {
    if (commonStore.token) {
      userStore.getUser().finally(() => commonStore.setAppLoaded());
    } else {
      commonStore.setAppLoaded();
    }
  }, [commonStore, userStore])

  if (!commonStore.appLoaded) return <LoadingComponent content='Loading app...' />

  return (
    <>
      <ToastContainer position='bottom-right' hideProgressBar />
      <ModalContainer />
      <Route exact path='/' component={HomePage} />
      <Route
        path={'/(.+)'}
        render={() => (
          <>
            <NavBar />
            <Container style={{marginTop: '7em'}}>
              <Switch>
                <PrivateRoute exact path='/smurfs' component={SmurfDashboard} />
                <PrivateRoute key={location.key} path='/smurfs/new' component={SmurfForm} />
                <PrivateRoute key={location.key} path='/smurfs/:id/edit' component={SmurfForm} />
                <PrivateRoute path='/smurfs/:id' component={SmurfDetails} />
                <PrivateRoute exact path='/glossary' component={GlossaryDashboard} />
                <PrivateRoute exact path='/glossary/new' component={TermDetails} />
                <PrivateRoute exact path='/glossary/:id' component={TermDetails} />
                <PrivateRoute exact path='/places' component={PlacesDashboard} />
                <PrivateRoute exact path='/places/new' component={PlaceDetails} />
                <PrivateRoute exact path='/places/:id' component={PlaceDetails} />
                <PrivateRoute exact path='/photos' component={PhotosDashboard} />
                <PrivateRoute exact path='/photos/new' component={PhotoDetails} />
                <PrivateRoute exact path='/photos/:id' component={PhotoDetails} />
                <PrivateRoute exact path='/people' component={PeopleDashboard} />
                <PrivateRoute exact path='/people/new' component={CreatePersonForm} />
                <PrivateRoute exact path='/map' component={MapDashboard} />
                <PrivateRoute exact path='/data-tools' component={EncyclopediaData} />
                <Redirect exact from='/people/data' to='/data-tools' />
                <PrivateRoute exact path='/people/:id' component={PersonDetails} />
                <PrivateRoute exact path='/people/:id/lifeline' component={PersonLifeline} />
                <Route path='/manage/:id' render={({ match }) => <Redirect to={'/smurfs/' + match.params.id + '/edit'} />} />
                <Route path={['/createPerson', '/createSmurf']} render={() => <Redirect to='/smurfs/new' />} />
                <Route path='/server-error' component={ServerError} />
                <Route component={NotFound} />
              </Switch>
            </Container>
          </>
        )}
      />
    </>
  );
}

export default observer(App);
