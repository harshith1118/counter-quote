import type {
  CornerRole,
  CornerSelection,
  CornerTreatment,
  DesignObject,
  DimensionKey,
  EdgeProfile,
  EdgeRole,
  EdgeSelection,
  Material,
  ShapeKind,
} from '../api';

export type DimensionInput = string | number;

export interface DesignFormState {
  shape: ShapeKind;
  dimensions: Record<string, DimensionInput>;
  edges: EdgeSelection[];
  corners: CornerSelection[];
  sinkCutouts: { count: DimensionInput };
}

export const MATERIALS: readonly Material[] = ['Granite', 'Quartz', 'Marble'];
export const SHAPES: readonly ShapeKind[] = ['rectangle', 'lShape', 'uShape'];

export const EDGE_ROLES: readonly EdgeRole[] = ['wall', 'none', 'finish', 'unclassified'];
export const EDGE_PROFILES: readonly EdgeProfile[] = ['eased', 'bullnose'];
export const CORNER_ROLES: readonly CornerRole[] = ['wall', 'none', 'finish', 'unclassified'];
export const CORNER_TREATMENTS: readonly CornerTreatment[] = ['square', 'rounded'];

export const SHAPE_METADATA: Record<
  ShapeKind,
  { dimensionKeys: readonly DimensionKey[]; vertexCount: number }
> = {
  rectangle: {
    dimensionKeys: ['widthIn', 'depthIn'],
    vertexCount: 4,
  },
  lShape: {
    dimensionKeys: ['overallWidthIn', 'overallDepthIn', 'legDepthIn', 'legWidthIn'],
    vertexCount: 6,
  },
  uShape: {
    dimensionKeys: [
      'overallWidthIn',
      'overallDepthIn',
      'backDepthIn',
      'leftLegWidthIn',
      'rightLegWidthIn',
    ],
    vertexCount: 8,
  },
};

const MAX_DIMENSION_IN = 1000;
const MAX_FRACTIONAL_DIGITS = 6;
const MAX_SINK_COUNT = 2147483647;

export class DesignValidationError extends Error {
  readonly errors: readonly string[];

  constructor(errors: readonly string[]) {
    super(errors.join(' '));
    this.name = 'DesignValidationError';
    this.errors = errors;
  }
}

export function edgeIds(shape: ShapeKind): string[] {
  return buildIds('edge', SHAPE_METADATA[shape].vertexCount);
}

export function cornerIds(shape: ShapeKind): string[] {
  return buildIds('corner', SHAPE_METADATA[shape].vertexCount);
}

export function createEmptyDesign(shape: ShapeKind): DesignFormState {
  const dimensions: Record<string, DimensionInput> = {};
  for (const key of SHAPE_METADATA[shape].dimensionKeys) {
    dimensions[key] = '';
  }

  return {
    shape,
    dimensions,
    edges: edgeIds(shape).map((id) => ({
      id,
      role: 'unclassified',
      profileId: null,
    })),
    corners: cornerIds(shape).map((id) => ({
      id,
      role: 'unclassified',
      treatmentId: null,
    })),
    sinkCutouts: { count: 0 },
  };
}

export interface DesignPoint {
  x: number;
  y: number;
}

export interface CountertopGeometry {
  vertices: DesignPoint[];
  dimensions: Record<string, number>;
}

/**
 * Mirrors GeometryCalculator.Vertices: vertex index is the canonical edge/corner ID suffix.
 * Returns null unless all dimensions for the selected shape are valid.
 */
export function getCountertopGeometry(
  form: DesignFormState | null | undefined,
): CountertopGeometry | null {
  if (!form || !SHAPES.includes(form.shape)) {
    return null;
  }

  const dimensions = parseDesignDimensions(form);
  if (!dimensions) {
    return null;
  }

  switch (form.shape) {
    case 'rectangle':
      return {
        dimensions,
        vertices: [
          point(0, 0),
          point(dimensions.widthIn, 0),
          point(dimensions.widthIn, dimensions.depthIn),
          point(0, dimensions.depthIn),
        ],
      };
    case 'lShape': {
      // Same derivation as LShapeDesign.NotchWidthIn/NotchDepthIn.
      const notchWidth = dimensions.overallWidthIn - dimensions.legWidthIn;
      const notchDepth = dimensions.overallDepthIn - dimensions.legDepthIn;

      return {
        dimensions,
        vertices: [
          point(notchWidth, 0),
          point(dimensions.overallWidthIn, 0),
          point(dimensions.overallWidthIn, dimensions.overallDepthIn),
          point(0, dimensions.overallDepthIn),
          point(0, notchDepth),
          point(notchWidth, notchDepth),
        ],
      };
    }
    case 'uShape': {
      // Same derivation as UShapeDesign.OpeningDepthIn and GeometryCalculator's rightStart.
      const rightStart = dimensions.overallWidthIn - dimensions.rightLegWidthIn;
      const openingDepth = dimensions.overallDepthIn - dimensions.backDepthIn;

      return {
        dimensions,
        vertices: [
          point(0, 0),
          point(dimensions.leftLegWidthIn, 0),
          point(dimensions.leftLegWidthIn, openingDepth),
          point(rightStart, openingDepth),
          point(rightStart, 0),
          point(dimensions.overallWidthIn, 0),
          point(dimensions.overallWidthIn, dimensions.overallDepthIn),
          point(0, dimensions.overallDepthIn),
        ],
      };
    }
  }
}

export function validateDesignForm(form: DesignFormState): string[] {
  return parseDesignForm(form).errors.slice();
}

export function buildDesignPayload(form: DesignFormState): DesignObject {
  const { value, errors } = parseDesignForm(form);
  if (value === null) {
    throw new DesignValidationError(errors);
  }

  return value;
}

export function parseDesignToForm(design: DesignObject | null | undefined): DesignFormState | null {
  if (!design || !SHAPES.includes(design.shape)) {
    return null;
  }

  const keys = SHAPE_METADATA[design.shape].dimensionKeys;
  const dimensions: Record<string, DimensionInput> = {};
  const storedDimensions = design.dimensions as Record<string, number | undefined>;
  for (const key of keys) {
    const value = storedDimensions[key];
    dimensions[key] = typeof value === 'number' ? formatDimensionForInput(value) : '';
  }

  const storedEdges = design.edges ?? [];
  const edges = edgeIds(design.shape).map((id) => {
    const stored = storedEdges.find((edge) => edge.id === id);
    return {
      id,
      role: stored?.role ?? 'unclassified',
      profileId: stored?.profileId ?? null,
    };
  });

  const storedCorners = design.corners ?? [];
  const corners = cornerIds(design.shape).map((id) => {
    const stored = storedCorners.find((corner) => corner.id === id);
    return {
      id,
      role: stored?.role ?? 'unclassified',
      treatmentId: stored?.treatmentId ?? null,
    };
  });

  const count = design.sinkCutouts?.count;
  return {
    shape: design.shape,
    dimensions,
    edges,
    corners,
    sinkCutouts: { count: typeof count === 'number' ? String(count) : 0 },
  };
}

interface ParsedDesignForm {
  value: DesignObject | null;
  errors: string[];
}

function parseDesignForm(form: DesignFormState | null | undefined): ParsedDesignForm {
  const errors: string[] = [];

  if (!form || typeof form !== 'object') {
    return { value: null, errors: ['Design form is required.'] };
  }

  if (!SHAPES.includes(form.shape)) {
    return { value: null, errors: ['Shape is required.'] };
  }

  const shape = form.shape;
  const dimensionKeys = SHAPE_METADATA[shape].dimensionKeys;
  const rawDimensions = form.dimensions ?? {};
  const actualKeys = Object.keys(rawDimensions);

  for (const key of dimensionKeys) {
    if (!Object.prototype.hasOwnProperty.call(rawDimensions, key)) {
      errors.push(`Dimensions are missing '${key}'.`);
    }
  }

  for (const key of actualKeys) {
    if (!(dimensionKeys as readonly string[]).includes(key)) {
      errors.push(`Unexpected dimension '${key}'.`);
    }
  }

  const parsedDimensions: Record<string, number> = {};
  for (const key of dimensionKeys) {
    const value = parseDimensionInput(key, rawDimensions[key], errors);
    if (value !== null) {
      parsedDimensions[key] = value;
    }
  }

  validateShapeFit(shape, parsedDimensions, errors);

  const expectedEdgeIds = edgeIds(shape);
  const expectedCornerIds = cornerIds(shape);
  const edges = buildCanonicalEdges(form.edges, expectedEdgeIds, errors);
  const corners = buildCanonicalCorners(form.corners, expectedCornerIds, errors);
  const sinkCount = parseSinkCount(form.sinkCutouts?.count, errors);

  if (errors.length > 0) {
    return { value: null, errors };
  }

  switch (shape) {
    case 'rectangle':
      return {
        value: {
          shape,
          dimensions: {
            widthIn: parsedDimensions.widthIn!,
            depthIn: parsedDimensions.depthIn!,
          },
          edges,
          corners,
          sinkCutouts: { count: sinkCount! },
        },
        errors,
      };
    case 'lShape':
      return {
        value: {
          shape,
          dimensions: {
            overallWidthIn: parsedDimensions.overallWidthIn!,
            overallDepthIn: parsedDimensions.overallDepthIn!,
            legDepthIn: parsedDimensions.legDepthIn!,
            legWidthIn: parsedDimensions.legWidthIn!,
          },
          edges,
          corners,
          sinkCutouts: { count: sinkCount! },
        },
        errors,
      };
    case 'uShape':
      return {
        value: {
          shape,
          dimensions: {
            overallWidthIn: parsedDimensions.overallWidthIn!,
            overallDepthIn: parsedDimensions.overallDepthIn!,
            backDepthIn: parsedDimensions.backDepthIn!,
            leftLegWidthIn: parsedDimensions.leftLegWidthIn!,
            rightLegWidthIn: parsedDimensions.rightLegWidthIn!,
          },
          edges,
          corners,
          sinkCutouts: { count: sinkCount! },
        },
        errors,
      };
  }
}

function buildIds(prefix: 'edge' | 'corner', count: number): string[] {
  return Array.from({ length: count }, (_, index) => `${prefix}-${index}`);
}

function point(x: number, y: number): DesignPoint {
  return { x, y };
}

function parseDesignDimensions(
  form: DesignFormState | null | undefined,
): Record<string, number> | null {
  if (!form || !SHAPES.includes(form.shape)) {
    return null;
  }

  const dimensionKeys = SHAPE_METADATA[form.shape].dimensionKeys;
  const rawDimensions = form.dimensions ?? {};
  const parsedDimensions: Record<string, number> = {};
  const errors: string[] = [];

  for (const key of dimensionKeys) {
    const value = parseDimensionInput(key, rawDimensions[key], errors);
    if (value !== null) {
      parsedDimensions[key] = value;
    }
  }

  validateShapeFit(form.shape, parsedDimensions, errors);
  return errors.length === 0 ? parsedDimensions : null;
}

function parseDimensionInput(name: string, raw: DimensionInput | undefined, errors: string[]): number | null {
  const text = typeof raw === 'number' ? String(raw) : (raw ?? '').trim();

  if (text === '') {
    errors.push(`${name} is required.`);
    return null;
  }

  if (!/^\d+(?:\.\d+)?$/.test(text)) {
    errors.push(`${name} must be a positive decimal number.`);
    return null;
  }

  const fraction = text.split('.')[1] ?? '';
  if (fraction.length > MAX_FRACTIONAL_DIGITS) {
    errors.push(`${name} must have at most ${MAX_FRACTIONAL_DIGITS} fractional digits.`);
    return null;
  }

  const value = Number(text);
  if (!Number.isFinite(value)) {
    errors.push(`${name} must be a finite number.`);
    return null;
  }

  if (value <= 0) {
    errors.push(`${name} must be greater than zero.`);
    return null;
  }

  if (value > MAX_DIMENSION_IN) {
    errors.push(`${name} must not exceed ${MAX_DIMENSION_IN} inches.`);
    return null;
  }

  return value;
}

function validateShapeFit(
  shape: ShapeKind,
  dimensions: Record<string, number>,
  errors: string[],
): void {
  if (shape === 'lShape') {
    if (
      dimensions.legWidthIn !== undefined &&
      dimensions.overallWidthIn !== undefined &&
      dimensions.legWidthIn >= dimensions.overallWidthIn
    ) {
      errors.push('legWidthIn must be less than overallWidthIn.');
    }

    if (
      dimensions.legDepthIn !== undefined &&
      dimensions.overallDepthIn !== undefined &&
      dimensions.legDepthIn >= dimensions.overallDepthIn
    ) {
      errors.push('legDepthIn must be less than overallDepthIn.');
    }
  }

  if (shape === 'uShape') {
    if (
      dimensions.backDepthIn !== undefined &&
      dimensions.overallDepthIn !== undefined &&
      dimensions.backDepthIn >= dimensions.overallDepthIn
    ) {
      errors.push('backDepthIn must be less than overallDepthIn.');
    }

    if (
      dimensions.rightLegWidthIn !== undefined &&
      dimensions.overallWidthIn !== undefined &&
      dimensions.rightLegWidthIn >= dimensions.overallWidthIn
    ) {
      errors.push('rightLegWidthIn must be less than overallWidthIn.');
    }

    if (
      dimensions.leftLegWidthIn !== undefined &&
      dimensions.rightLegWidthIn !== undefined &&
      dimensions.overallWidthIn !== undefined &&
      dimensions.leftLegWidthIn + dimensions.rightLegWidthIn >= dimensions.overallWidthIn
    ) {
      errors.push('leftLegWidthIn plus rightLegWidthIn must be less than overallWidthIn.');
    }
  }
}

function collectSelections<T extends { id: string }>(
  selections: readonly T[] | undefined,
  expectedIds: readonly string[],
  label: 'edge' | 'corner',
  errors: string[],
): Map<string, T> {
  const byId = new Map<string, T>();

  if (!Array.isArray(selections)) {
    errors.push(`${label} selections are required.`);
    return byId;
  }

  selections.forEach((selection, index) => {
    const id = selection?.id;
    if (typeof id !== 'string' || id.trim() === '') {
      errors.push(`A ${label} selection at index ${index} is missing an ID.`);
      return;
    }

    if (byId.has(id)) {
      errors.push(`Duplicate ${label} ID '${id}'.`);
    } else {
      byId.set(id, selection);
    }

    if (!expectedIds.includes(id)) {
      errors.push(`Unexpected ${label} ID '${id}'.`);
    }
  });

  for (const id of expectedIds) {
    if (!byId.has(id)) {
      errors.push(`Missing ${label} ID '${id}'.`);
    }
  }

  return byId;
}

function buildCanonicalEdges(
  selections: readonly EdgeSelection[] | undefined,
  expectedIds: readonly string[],
  errors: string[],
): EdgeSelection[] {
  const byId = collectSelections(selections, expectedIds, 'edge', errors);

  return expectedIds.map((id) => {
    const selection = byId.get(id);
    const role = selection?.role ?? 'unclassified';
    const profileId = selection?.profileId ?? null;

    if (!EDGE_ROLES.includes(role)) {
      errors.push(`Edge '${id}' has an unsupported role.`);
    }

    if (profileId !== null && !EDGE_PROFILES.includes(profileId)) {
      errors.push(`Edge '${id}' has an unsupported profile.`);
    }

    if (role === 'finish' && profileId === null) {
      errors.push(`Edge '${id}' with role 'finish' requires a profile.`);
    }

    return {
      id,
      role: EDGE_ROLES.includes(role) ? role : 'unclassified',
      profileId: profileId !== null && EDGE_PROFILES.includes(profileId) ? profileId : null,
    };
  });
}

function buildCanonicalCorners(
  selections: readonly CornerSelection[] | undefined,
  expectedIds: readonly string[],
  errors: string[],
): CornerSelection[] {
  const byId = collectSelections(selections, expectedIds, 'corner', errors);

  return expectedIds.map((id) => {
    const selection = byId.get(id);
    const role = selection?.role ?? 'unclassified';
    const treatmentId = selection?.treatmentId ?? null;

    if (!CORNER_ROLES.includes(role)) {
      errors.push(`Corner '${id}' has an unsupported role.`);
    }

    if (treatmentId !== null && !CORNER_TREATMENTS.includes(treatmentId)) {
      errors.push(`Corner '${id}' has an unsupported treatment.`);
    }

    if (role === 'finish' && treatmentId === null) {
      errors.push(`Corner '${id}' with role 'finish' requires a treatment.`);
    }

    return {
      id,
      role: CORNER_ROLES.includes(role) ? role : 'unclassified',
      treatmentId:
        treatmentId !== null && CORNER_TREATMENTS.includes(treatmentId) ? treatmentId : null,
    };
  });
}

function parseSinkCount(raw: DimensionInput | undefined, errors: string[]): number | null {
  const text = typeof raw === 'number' ? String(raw) : (raw ?? '').trim();

  if (!/^\d+$/.test(text)) {
    errors.push('Sink cutout count must be an integer greater than or equal to zero.');
    return null;
  }

  const count = Number(text);
  if (!Number.isSafeInteger(count) || count < 0 || count > MAX_SINK_COUNT) {
    errors.push('Sink cutout count must be a valid non-negative 32-bit integer.');
    return null;
  }

  return count;
}

function formatDimensionForInput(value: number): string {
  return Number.isFinite(value) ? String(value) : '';
}
