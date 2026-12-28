# Smurfs WebClient

Run the Smurfs API with its HTTP launch profile from the repository root.

```powershell
dotnet run --project src/Smurfs.API --launch-profile http
```

From `src/Smurfs.WebClient`, install the dependencies and start the development server.

```text
npm ci
npm start
```

Open [the WebClient](http://localhost:3000) and sign in. The development client calls `http://localhost:5040/api`. The production client calls `/api` on the same origin.

## Workflows

- **Smurfs** opens the catalog. Search by name and infection status, choose the sort order, or open a Smurf to edit or delete it.
- **People** opens the Encyclopedia. Set **Valid on** and **Known at** in **Bitemporal view**, then apply the settings with **Search**. **Include dead** adds deceased people to the results. Person details, relations, and lifelines are read-only when viewing a historical snapshot.
- **Glossary** lists term names only. Search by name, sort by name or newest first, and open a term to read its category, description and source and follow related terms. Create, edit and delete terms and their directed relations in **Current knowledge**. A **Historical snapshot** is read-only.
- **Places** lists place names only. Open a place to view its coordinates. Search by name and sort by name or newest first. Create, edit and delete places in **Current knowledge**. Latitude and longitude are independently optional. Historical snapshots are read-only.
- **Photos** lists file paths. Filter by path and title, sort by path or newest first, and open a photo to inspect its metadata. For managed originals, [compare registered paths and inspect source occurrences](../../docs/behavioral/http-api.md#inspect-a-managed-photo). Create, edit and delete registrations in **Current knowledge**. Historical snapshots are read-only. Files stay on disk and are never uploaded or removed by these controls.
- **Data tools** opens `/data-tools`. Choose **People** (default), **Glossary**, **Places**, **Photos** or **Entire Encyclopedia** for export, validation, restore, checks and permanent clearing. All new backups use format 6 and specify their scope explicitly. Entire Encyclopedia includes all four datasets. Native imports still accept formats 1 through 5 for their original scopes. Photos and combined exports preserve registration history and metadata. Back up image files separately. Type `CLEAR PHOTOS` to remove photo registrations without touching the files. Glossary and Entire Encyclopedia validation and restore reports show separate counts for terms, term versions, term relations and term relation versions. **Check data** also counts active term relations and their current versions in these scopes. Follow a finding to an available term to inspect its relations. Both backups preserve the category and source of each term version. Older files without these fields restore them as null. Combined backups before format 5 omit Photos. Format 2 also omits Places. A backup must match the selected scope. Changing scope requires fresh validation and cancels any pending clear confirmation.

See the [WebClient and HTTP API workflows](../../docs/behavioral/http-api.md) for the full behavior and the [use-case catalog](../../docs/requirements/use-cases.md) for scenarios and exceptions.

## Tests and build

- `npm test` runs the WebClient tests in watch mode. Use `npm test -- --watchAll=false --runInBand` for one run.
- `npm run build --ignore-scripts` creates the production bundle in `build`. Use the deployment steps in the [Smurfs API README](../Smurfs.API/README.md) to publish it through the API.

## Map

Open **Map** to see places in blue and photos in green. Select a marker to see all records at that point. Follow a link and use **Back to Map** to restore the view. **Name contains** matches place names and photo titles, falling back to the file path for untitled photos. Enter **Known at** in local time and choose **Search** for a historical snapshot. **Reset** returns to current data and clears the name filter. **Zoom to fit** frames the visible layers.

The background requires access to tile.openstreetmap.org. Tile requests reveal the viewed area to the provider. Marker labels and file paths stay in the application. Review the [OpenStreetMap tile usage policy](https://operations.osmfoundation.org/policies/tiles/) before deployment.

## Named photo sources

Managed photo provenance shows the catalog source name with an expandable ID. Unnamed sources retain their original ID. Configure names in the [API Console](../../docs/api-console-guide.md#import-photos-by-name).

## Photo capture dates

Use **Photos** under **Current knowledge** to edit the capture date and dating evidence. See the [walkthrough](../../docs/behavioral/http-api.md#edit-capture-dates-in-the-webclient). Saving metadata leaves managed files in place.

In **Photos**, [search by capture date](../../docs/behavioral/http-api.md#search-photos-by-capture-date) using a year, month or day at either end of the period.
