import type { JobResponse, QuoteReason, QuoteValidation } from '../api';

interface QuoteStatusProps {
  job: JobResponse;
  dirty: boolean;
}

const STATUS_LABELS: Record<string, string> = {
  draft: 'Draft',
  incomplete: 'Incomplete',
  staleQuote: 'Stale quote',
  complete: 'Complete',
};

const REASON_LABELS: Partial<Record<QuoteReason, string>> = {
  pricingRatesUnconfigured: 'Pricing rates have not been configured or approved.',
  gstUnconfigured: 'GST has not been configured.',
  cornerRateUnavailable: 'Corner pricing rates are unavailable.',
  sinkCutoutRateUnavailable: 'Sink cutout pricing rates are unavailable.',
  rateCardResolutionUnavailableInPhase2: 'Rate card resolution is not available in this phase.',
  unclassifiedEdges: 'One or more edges are unclassified.',
  unclassifiedCorners: 'One or more corners are unclassified.',
  rateCardNotFound: 'The requested rate card was not found.',
  pricingRateMissing: 'A required pricing rate is missing from the selected rate card.',
};

function humanizeReason(reason: string): string {
  if (reason in REASON_LABELS) {
    return REASON_LABELS[reason as QuoteReason]!;
  }

  const spaced = reason
    .replace(/([a-z0-9])([A-Z])/g, '$1 $2')
    .replace(/[_-]+/g, ' ')
    .trim();
  return spaced.length > 0 ? `${spaced}.` : 'An additional quote reason was reported.';
}

function boolLabel(value: boolean | null): string {
  if (value === true) return 'Yes';
  if (value === false) return 'No';
  return 'Not available';
}

function reasonsHeading(status: QuoteValidation['reportedStatus']): string {
  if (status === 'staleQuote') {
    return 'Why this quote needs review';
  }
  if (status === 'draft') {
    return 'Why this quote is still a draft';
  }
  return 'Why this quote is incomplete';
}

function formatMoney(amount: number, currency: string): string {
  try {
    return new Intl.NumberFormat('en-IN', {
      style: 'currency',
      currency,
      maximumFractionDigits: 2,
      minimumFractionDigits: 2,
    }).format(amount);
  } catch {
    return `${currency} ${amount.toFixed(2)}`;
  }
}

export function QuoteStatus({ job, dirty }: QuoteStatusProps) {
  const validation = job.quoteValidation;
  const quote = job.quote;
  const reasons = validation.reasons.length > 0 ? validation.reasons : (quote?.reasons ?? []);
  const pricing = quote?.pricing;
  const hasTotal = pricing?.total != null && pricing?.currencyCode != null;
  const isDemoEstimate = validation.reportedStatus === 'complete' && pricing?.isDemo === true && hasTotal;
  const statusClass = validation.reportedStatus;

  return (
    <section className={`card quote-status-card quote-status-${statusClass}`}>
      <div className="section-heading">
        <h2>Quote status</h2>
        <span className={`status-pill status-pill-${statusClass}`}>
          {STATUS_LABELS[validation.reportedStatus] ?? validation.reportedStatus}
        </span>
      </div>

      {dirty && (
        <p className="quote-notice">
          You have unsaved changes. The quote status below reflects the last saved design, not the
          current edits.
        </p>
      )}

      <dl className="quote-meta">
        <div>
          <dt>Reported status</dt>
          <dd>{STATUS_LABELS[validation.reportedStatus] ?? validation.reportedStatus}</dd>
        </div>
        <div>
          <dt>Stored status</dt>
          <dd>{STATUS_LABELS[validation.storedStatus] ?? validation.storedStatus}</dd>
        </div>
        <div>
          <dt>Fingerprint matches</dt>
          <dd>{boolLabel(validation.fingerprintMatches)}</dd>
        </div>
        <div>
          <dt>Rate card available</dt>
          <dd>{boolLabel(validation.rateCardAvailable)}</dd>
        </div>
      </dl>

      {reasons.length > 0 && (
        <div className="quote-section">
          <h3>{reasonsHeading(validation.reportedStatus)}</h3>
          <ul className="quote-reasons">
            {reasons.map((reason, index) => (
              <li key={`${reason}-${index}`}>{humanizeReason(reason)}</li>
            ))}
          </ul>
        </div>
      )}

      <div className="quote-section">
        <h3>{isDemoEstimate ? 'Demo estimate' : 'Price'}</h3>
        {isDemoEstimate && pricing?.charges && pricing.lineItems ? (
          <div className="demo-estimate">
            <p className="quote-notice demo-estimate-notice">
              DEMO ESTIMATE — Uses illustrative Bengaluru pricing assumptions. These are not
              supplier-approved rates. GST is excluded. Confirm actual supplier rates before
              issuing a customer quotation.
            </p>
            <table className="quote-breakdown">
              <tbody>
                <tr>
                  <th>Material ({pricing.lineItems.material.material})</th>
                  <td>{formatMoney(pricing.charges.material.amount, pricing.currencyCode!)}</td>
                </tr>
                <tr>
                  <th>Fabrication + installation</th>
                  <td>{formatMoney(pricing.charges.fabricationInstallation.amount, pricing.currencyCode!)}</td>
                </tr>
                <tr>
                  <th>Edge profiling</th>
                  <td>{formatMoney(pricing.charges.edgeProfiling.amount, pricing.currencyCode!)}</td>
                </tr>
                <tr>
                  <th>Corner treatment</th>
                  <td>{formatMoney(pricing.charges.cornerTreatment.amount, pricing.currencyCode!)}</td>
                </tr>
                <tr>
                  <th>Sink cutouts</th>
                  <td>{formatMoney(pricing.charges.sinkCutouts.amount, pricing.currencyCode!)}</td>
                </tr>
                <tr className="quote-total-row">
                  <th>Total demo estimate</th>
                  <td>{formatMoney(pricing.total!, pricing.currencyCode!)}</td>
                </tr>
              </tbody>
            </table>
            <dl className="quote-meta">
              <div>
                <dt>Currency</dt>
                <dd>{pricing.currencyCode}</dd>
              </div>
              <div>
                <dt>Rate card</dt>
                <dd>
                  {quote?.requestedRateCard?.rateCardId} v{quote?.requestedRateCard?.rateCardVersion}
                </dd>
              </div>
              <div>
                <dt>Pricing basis</dt>
                <dd>{quote?.requestedRateCard?.pricingBasis ?? 'Not specified'}</dd>
              </div>
              <div>
                <dt>Rate status</dt>
                <dd>{pricing.isDemo ? 'Demo / illustrative (not supplier-approved)' : 'Approved'}</dd>
              </div>
              <div>
                <dt>GST</dt>
                <dd>{pricing.gstConfigured ? 'Configured' : 'Excluded / not configured'}</dd>
              </div>
            </dl>
          </div>
        ) : hasTotal ? (
          <p className="quote-price">
            Total: {pricing!.currencyCode} {String(pricing!.total)}
          </p>
        ) : (
          <p className="muted">
            {validation.reportedStatus === 'staleQuote'
              ? 'The saved quote is stale. Save or refresh the design to get an up-to-date estimate. An incomplete or stale quote is not a final customer quotation.'
              : 'A complete estimate is unavailable. An incomplete quote is not a final customer quotation.'}
          </p>
        )}
      </div>
    </section>
  );
}
