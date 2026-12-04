# Demo boundary data (Natural Earth)

The `/maps` demo's boundaries. Demo data only: the BlazorDX libraries ship none.

| File | Source (Natural Earth 1:110m, GeoJSON) | Source sha256 |
| --- | --- | --- |
| `countries-110m.json` | `ne_110m_admin_0_countries.geojson` (177 features) | `6866c877d39cba9c357620878839b336d569f8c662d3cfab4cb1dbe2d39c977f` |
| `us-states-110m.json` | `ne_110m_admin_1_states_provinces.geojson` (50 states and DC) | `0067dec6a2c4f9c7a644bf7a9a46163d8d881595953326d0c67d89934190aefe` |

**Licence.** Natural Earth is in the public domain (<https://www.naturalearthdata.com/about/terms-of-use/>);
made with Natural Earth.

**Trimming.** Every feature keeps its geometry and two fields: `id` (countries: `ISO_A3_EH`, or
`ADM0_A3` for N. Cyprus, Somaliland and Kosovo, which have none; states: `postal`) and
`properties.name` (countries: `NAME`; states: `name`). Every other property, `bbox` and `crs` are
dropped. Coordinates are rounded to 2 decimals (about 1 km), a position equal to the one before it
is dropped, and a ring left with fewer than three distinct positions is dropped. Natural Earth
already splits features at ±180°, so nothing crosses the antimeridian.
