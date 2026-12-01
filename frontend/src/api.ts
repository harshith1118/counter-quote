export type Material = 'Granite' | 'Quartz' | 'Marble';
export type ShapeKind = 'rectangle' | 'lShape' | 'uShape';
export type EdgeRole = 'wall' | 'none' | 'finish' | 'unclassified';
export type EdgeProfile = 'eased' | 'bullnose';
export type CornerRole = 'wall' | 'none' | 'finish' | 'unclassified';
export type CornerTreatment = 'square' | 'rounded';

export type QuoteReason =
  | 'pricingRatesUnconfigured'
  | 'gstUnconfigured'
  | 'cornerRateUnavailable'
  | 'sinkCutoutRateUnavailable'
  | 'rateCardResolutionUnavailableInPhase2'
  | 'unclassifiedEdges'
  | 'unclassifiedCorners'
  | 'rateCardNotFound'
  | 'pricingRateMissing';

export type RectangleDimensionKey = 'widthIn' | 'depthIn';
export type LShapeDimensionKey =
  | 'overallWidthIn'
  | 'overallDepthIn'
  | 'legDepthIn'
  | 'legWidthIn';
export type UShapeDimensionKey =
  | 'overallWidthIn'
  | 'overallDepthIn'
  | 'backDepthIn'
  | 'leftLegWidthIn'
  | 'rightLegWidthIn';
export type DimensionKey = RectangleDimensionKey | LShapeDimensionKey | UShapeDimensionKey;

export interface EdgeSelection {
  id: string;
  role: EdgeRole;
  profileId: EdgeProfile | null;
}

export interface CornerSelection {
  id: string;
  role: CornerRole;
  treatmentId: CornerTreatment | null;
}

export interface SinkCutouts {
  count: number;
}

export interface RectangleDesignObject {
  shape: 'rectangle';
  dimensions: Record<RectangleDimensionKey, number>;
  edges: EdgeSelection[];
  corners: CornerSelection[];
  sinkCutouts: SinkCutouts;
}

export interface LShapeDesignObject {
  shape: 'lShape';
  dimensions: Record<LShapeDimensionKey, number>;
  edges: EdgeSelection[];
  corners: CornerSelection[];
  sinkCutouts: SinkCutouts;
}

export interface UShapeDesignObject {
  shape: 'uShape';
  dimensions: Record<UShapeDimensionKey, number>;
  edges: EdgeSelection[];
  corners: CornerSelection[];
  sinkCutouts: SinkCutouts;
}

export type DesignObject = RectangleDesignObject | LShapeDesignObject | UShapeDesignObject;

export interface QuoteGeometryArea {
  sqIn: number;
  sqFt: number;
}

export interface QuoteGeometryPerimeter {
  in: number;
  runningFt: number;
}

export interface QuoteGeometryEdge {
  id: string;
  lengthIn: number;
  lengthRunningFt: number;
}

export interface QuoteGeometryCorner {
  id: string;
  classification: 'convex' | 'concave';
}

export interface QuoteGeometry {
  area: QuoteGeometryArea;
  perimeter: QuoteGeometryPerimeter;
  edges: QuoteGeometryEdge[];
  corners: QuoteGeometryCorner[];
}

export interface RequestedRateCard {
  rateCardId: string;
  rateCardVersion: string;
  resolutionState: 'notResolvedInPhase2' | 'resolved';
  resolutionAttempted: boolean;
  isDemo?: boolean;
  status?: 'Demo' | 'Approved' | string;
  market?: string;
  pricingBasis?: string;
  gstConfigured?: boolean;
  contentHash?: string;
}

export interface QuoteCharge {
  amount: number;
  currencyCode: string;
}

export interface QuoteMaterialLineItem {
  material: string;
  areaSqFt: number;
  ratePerSqFt: number;
  amount: number;
}

export interface QuoteFabricationLineItem {
  areaSqFt: number;
  ratePerSqFt: number;
  amount: number;
}

export interface QuoteEdgeLineItem {
  edgeId: string;
  profileId: string;
  lengthRunningFt: number;
  ratePerRunningFt: number;
  amount: number;
}

export interface QuoteCornerLineItem {
  cornerId: string;
  treatmentId: string;
  rateEach: number;
  amount: number;
}

export interface QuoteSinkLineItem {
  count: number;
  rateEach: number;
  amount: number;
}

export interface QuoteLineItems {
  material: QuoteMaterialLineItem;
  fabricationInstallation: QuoteFabricationLineItem;
  edgeProfiling: QuoteEdgeLineItem[];
  cornerTreatment: QuoteCornerLineItem[];
  sinkCutouts: QuoteSinkLineItem;
}

export interface QuoteCharges {
  material: QuoteCharge;
  fabricationInstallation: QuoteCharge;
  edgeProfiling: QuoteCharge;
  cornerTreatment: QuoteCharge;
  sinkCutouts: QuoteCharge;
}

export interface QuotePricing {
  currencyCode: string | null;
  subtotal: number | null;
  total: number | null;
  gstConfigured?: boolean;
  isDemo?: boolean;
  charges?: QuoteCharges;
  lineItems?: QuoteLineItems;
}

export interface QuoteObject {
  schemaVersion: number;
  status: 'draft' | 'incomplete' | 'complete';
  estimateClass: 'notApplicable' | 'unavailable' | 'demoEstimateUnavailable' | 'demoEstimate' | 'estimate';
  generatedAtUtc: string;
  fingerprint: string | null;
  geometry: QuoteGeometry | null;
  requestedRateCard: RequestedRateCard | null;
  reasons: QuoteReason[];
  pricing: QuotePricing;
}

export interface QuoteValidation {
  storedStatus: 'draft' | 'incomplete' | 'complete';
  reportedStatus: 'draft' | 'incomplete' | 'staleQuote' | 'complete';
  fingerprintMatches: boolean | null;
  rateCardAvailable: boolean | null;
  reasons: QuoteReason[];
}

export interface JobResponse {
  id: number;
  customerName: string;
  material: Material;
  createdDate: string;
  design: DesignObject | null;
  quote: QuoteObject | null;
  totalPrice: number | null;
  currencyCode: string | null;
  indicativeMarketRange: null;
  quoteValidation: QuoteValidation;
}

// Existing imports in the baseline pages use this name.
export type Job = JobResponse;

// The existing creation form supplies a plain string; the backend validates it.
export interface NewJob {
  customerName: string;
  material: string;
}

export interface UpdateJobPayload {
  customerName: string;
  material: Material;
  design: DesignObject | null;
}

async function request<T>(path: string, method = 'GET', body?: unknown): Promise<T> {
  const response = await fetch(path, {
    method,
    headers: body ? { 'Content-Type': 'application/json' } : undefined,
    body: body ? JSON.stringify(body) : undefined,
  });
  if (!response.ok) {
    const problem = await response.json().catch(() => null);
    const reasons = problem?.errors ? Object.values(problem.errors).flat().join(' ') : '';
    throw new Error(reasons || `Request failed (${response.status})`);
  }
  return response.json();
}

export const getJobs = () => request<JobResponse[]>('/api/jobs');
export const getJob = (id: number) => request<JobResponse>(`/api/jobs/${id}`);
export const createJob = (job: NewJob) => request<JobResponse>('/api/jobs', 'POST', job);

export const saveDesign = (id: number, payload: UpdateJobPayload) =>
  request<JobResponse>(`/api/jobs/${id}`, 'PUT', {
    customerName: payload.customerName,
    material: payload.material,
    design: payload.design,
  });
