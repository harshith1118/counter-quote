# Answers

- **Name:** Harshith D 
- **Email** : dharshith657@gmail.com

## 1. What did you need to research, and how did you do it?

I researched how countertop shops describe and price work rather than trying to present the demo rates as confirmed supplier prices. I looked at material-level guidance for quartz, granite and marble, Bengaluru-specific cost guidance, and a recent India countertop pricing article. These were useful for understanding the shape of a quote: material is commonly priced by area, and fabrication/installation, edge work and cutouts are usually discussed separately.

Sources used as indicative market references:

- https://aesthetixspaces.com/articles/kitchen-countertops-quartz-granite-marble
- https://www.homesquarecraft.com/how-much-do-kitchen-countertops-cost-in-bengaluru/
- https://www.interiordecordesigns.in/articles/kitchen-countertop-price-india-2026

These sources are **indicative market references, not supplier quotations**. I did not treat them as confirmed prices for a particular supplier, grade, city installation, or date. The rates in the app are deliberately labelled as illustrative Bengaluru demo assumptions.

## 2. How did you decide what to charge for, and how?

I used a separate pricing model so the estimate is understandable and so each part can be checked independently:

- **Material** is charged by square foot of chargeable countertop area using the selected material rate.
- **Fabrication and installation** is charged separately by square foot of the same area.
- **Exposed finished edges** are charged by running foot using the selected edge profile rate.
- **Finished corners** are charged per corner using the selected treatment rate.
- **Sink cutouts** are charged per cutout. This is only the fabrication cutout; there is no sink product price and no hob cutout.

Wall-facing edges are excluded because they are not exposed finished edge work and should not be profiled. `none` edges and any unclassified selections are also excluded from charges; unclassified edges or corners prevent a completed quote instead of being silently priced or treated as finished.

GST is not applied because it is not configured in this demo. Instead of inventing a tax treatment, the quote explicitly reports that GST is excluded/not configured.

The demo rate card uses separate material and fabrication/installation charges:

- Granite ₹300/sq ft, Quartz ₹750/sq ft, Marble ₹500/sq ft
- Fabrication + installation ₹70/sq ft
- Eased edge ₹75/running ft, Bullnose edge ₹125/running ft
- Sink cutout ₹1,000 each
- Rounded finished corner ₹100 each, Square finished corner ₹0 each

These are demo assumptions, not confirmed commercial rates. In particular, the corner rates are illustrative assumptions rather than researched supplier prices. Actual supplier rates, material grades, inclusions, taxes and measurement conventions need to be confirmed before issuing a real customer quotation.

## 3. How did you use AI? Where did it help, and how did you lead it?

AI coding assistance was used throughout the build, with **OpenCode as the primary coding agent**. It helped inspect the starter project, locate the existing contracts and architecture, plan the implementation in phases, generate and refine code, and review issues as they appeared.

I led the work incrementally. Before changing code, I reviewed the existing API/DTO structure, geometry calculator, validator, quote factory, frontend types and UI components. I then set scope constraints: preserve the React/Vite + ASP.NET Core/EF Core/SQLite architecture, keep the backend authoritative for pricing, do not change rates after the demo catalogue was chosen, keep GET read-only, and do not add unsupported features.

AI-generated work was checked with builds, automated backend tests, API smoke checks and browser QA. I reviewed test failures and UI behavior, then directed fixes where the output did not match the requirements. I did not treat AI output as automatically correct and did not rely on it to independently verify everything; the final behavior was checked against the running application and the test/build commands.

## 4. What would you ask an industry expert to check or improve this?

I would ask an industry expert to check:

- Whether the demo material rates match the intended market, material grades and slab quality assumptions.
- What fabrication and installation actually include: cutting, polishing, transport, fitting, silicone/seams, templating, and any minimum charges.
- Whether edge profiling should be charged only for exposed edges or whether shops use different conventions for mitres, joins and internal corners.
- Whether rounded and square corners should be charged differently, including concave versus convex corners.
- How sink cutouts are priced for different sink types, sizes, undermount versus topmount work, and whether reinforcement or sealing is included.
- The GST treatment for the relevant customer type and state, and whether the estimate should show pre-tax and post-tax totals.
- Measurement conventions: inches to square feet conversion, rounding, waste allowance, cutouts affecting area, and how L/U shapes are measured on site.

Their answers would be needed before replacing the demo catalogue with a supplier-approved rate card.

## 5. What did you leave out, and what would you work on next?

The app supports only rectangle, L-shape and U-shape designs. I left out freeform drawing, angled/non-90° legs, bumpouts and shapes with more than three legs.

Pricing is demo rather than supplier-approved, and GST is not configured. There is no authentication, production deployment, supplier integration, approval workflow or payment workflow.

Next, I would work on supplier-approved versioned rate cards with explicit effective dates, a GST configuration and tax display, more shape geometry with reliable validation, measurement notes/templates, and a review/approval step before a quote can be issued to a customer.

## How to run it

From a fresh unzip on Windows:

1. Install **.NET SDK 8.0 or newer**.
2. Install **Node.js 18.x, 20.x, or 22+** with npm (Node 20 LTS recommended).
3. Open PowerShell in the unzipped project folder.

Start the backend in one terminal:

```powershell
cd backend/CounterQuote.Api
dotnet run
```

The API listens at http://localhost:5080 and Swagger is at http://localhost:5080/swagger.

Start the frontend in a second terminal:

```powershell
cd frontend
npm install
npm run dev
```

Open http://localhost:5173 in a browser.

Run backend tests from the project folder:

```powershell
cd backend
dotnet test CounterQuote.sln
```

Run the frontend build:

```powershell
cd frontend
npm run build
```

Docker configuration files are included in the repository, but Docker was not available in the environment used to prepare these answers, so the Docker path was not verified here. The native commands above were used for development and QA.

## What we should know to evaluate it

Recommended evaluation journey:

1. Open the app at http://localhost:5173 and confirm the Jobs list loads.
2. Choose **New job**, enter a customer name, select a material, and save the job.
3. Open the job detail page and configure a rectangle: width and depth in inches.
4. Set edge roles/profiles and corner roles/treatments, add sink cutouts, then save.
5. Inspect the quotation: it should show the itemized demo breakdown, total, currency, demo disclaimer, rate-card ID/version, pricing basis and GST exclusion.
6. Change the shape to L-shape and then U-shape, configure dimensions, and save each one to confirm backend geometry and quote regeneration.
7. Change material and edge selections, save, and confirm the relevant charges update only after saving.
8. Refresh the page and confirm the saved design and quote remain unchanged.

Important things to know while evaluating:

- The displayed estimate is a **DEMO ESTIMATE** only. It uses illustrative Bengaluru pricing assumptions, is not supplier-approved, excludes GST, and must not be issued as a final customer quotation without confirming actual rates.
- The UI displays amounts returned by the backend; the frontend does not calculate prices.
- Incomplete or stale quotes do not show a misleading final total.
- Wall-facing, `none` and unclassified edges/corners are not charged; unclassified selections prevent completion.
- Supported shapes are only rectangle, L-shape and U-shape. There is no freeform, angled or bumpout drawing.
- There is no authentication, supplier integration, payment workflow or production deployment.

## Screenshots

- `screenshots/01-l-shape-editor.jpeg` — configured L-shape editor with dimensions, edge/corner selections and preview.
- `screenshots/02-demo-quote.jpeg` — completed demo estimate with itemized breakdown and disclaimer.
- `screenshots/03-jobs-list.jpeg` — Jobs list / overall application entry view.
