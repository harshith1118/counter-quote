import { useMemo, type ReactNode } from 'react';
import type {
  CornerRole,
  CornerSelection,
  CornerTreatment,
  EdgeProfile,
  EdgeRole,
  EdgeSelection,
  ShapeKind,
} from '../api';
import {
  EDGE_ROLES,
  cornerIds,
  edgeIds,
  getCountertopGeometry,
  type DesignFormState,
  type DesignPoint,
} from '../lib/design';

const VIEW_WIDTH = 620;
const VIEW_HEIGHT = 380;
const PADDING = 46;

const SHAPE_LABELS: Record<ShapeKind, string> = {
  rectangle: 'Rectangle',
  lShape: 'L-shape',
  uShape: 'U-shape',
};

const ROLE_LABELS: Record<EdgeRole | CornerRole, string> = {
  wall: 'Wall',
  none: 'None',
  finish: 'Finish',
  unclassified: 'Unclassified',
};

const PROFILE_LABELS: Record<EdgeProfile, string> = {
  eased: 'Eased',
  bullnose: 'Bullnose',
};

const TREATMENT_LABELS: Record<CornerTreatment, string> = {
  square: 'Square',
  rounded: 'Rounded',
};

const EDGE_DASH: Record<EdgeRole, string | undefined> = {
  wall: undefined,
  finish: undefined,
  none: '8 6',
  unclassified: '2 5',
};

interface ScreenPoint {
  x: number;
  y: number;
}

interface PreviewBounds {
  minX: number;
  minY: number;
  maxX: number;
  maxY: number;
  width: number;
  height: number;
}

interface PreviewTransform {
  scale: number;
  offsetX: number;
  offsetY: number;
  bounds: PreviewBounds;
  points: ScreenPoint[];
}

interface CornerLabelPoint extends ScreenPoint {
  anchor: 'start' | 'end';
}

function buildTransform(vertices: readonly DesignPoint[]): PreviewTransform | null {
  if (vertices.length < 3) {
    return null;
  }

  const xs = vertices.map((vertex) => vertex.x);
  const ys = vertices.map((vertex) => vertex.y);
  const minX = Math.min(...xs);
  const maxX = Math.max(...xs);
  const minY = Math.min(...ys);
  const maxY = Math.max(...ys);
  const width = maxX - minX;
  const height = maxY - minY;

  if (
    !Number.isFinite(width) ||
    !Number.isFinite(height) ||
    width <= 0 ||
    height <= 0
  ) {
    return null;
  }

  const scale = Math.min(
    (VIEW_WIDTH - PADDING * 2) / width,
    (VIEW_HEIGHT - PADDING * 2) / height,
  );
  if (!Number.isFinite(scale) || scale <= 0) {
    return null;
  }

  const offsetX = (VIEW_WIDTH - width * scale) / 2 - minX * scale;
  const offsetY = (VIEW_HEIGHT - height * scale) / 2 - minY * scale;

  return {
    scale,
    offsetX,
    offsetY,
    bounds: { minX, minY, maxX, maxY, width, height },
    points: vertices.map((vertex) => ({
      x: vertex.x * scale + offsetX,
      y: vertex.y * scale + offsetY,
    })),
  };
}

function toScreen(point: DesignPoint, transform: PreviewTransform): ScreenPoint {
  return {
    x: point.x * transform.scale + transform.offsetX,
    y: point.y * transform.scale + transform.offsetY,
  };
}

function formatDimension(value: number): string {
  return String(value);
}

function edgeTitle(edge: EdgeSelection): string {
  const role = ROLE_LABELS[edge.role];
  if (edge.role === 'finish' && edge.profileId) {
    return `${edge.id}: ${role} (${PROFILE_LABELS[edge.profileId]})`;
  }
  return `${edge.id}: ${role}`;
}

function cornerTitle(corner: CornerSelection): string {
  const role = ROLE_LABELS[corner.role];
  if (corner.role === 'finish' && corner.treatmentId) {
    return `${corner.id}: ${role} (${TREATMENT_LABELS[corner.treatmentId]})`;
  }
  return `${corner.id}: ${role}`;
}

function edgeLabelPoint(start: ScreenPoint, end: ScreenPoint): ScreenPoint {
  const dx = end.x - start.x;
  const dy = end.y - start.y;
  const length = Math.hypot(dx, dy) || 1;
  const offset = 14;

  return {
    x: (start.x + end.x) / 2 - (dy / length) * offset,
    y: (start.y + end.y) / 2 + (dx / length) * offset,
  };
}

function cornerLabelPoint(point: ScreenPoint): CornerLabelPoint {
  const labelToRight = point.x > VIEW_WIDTH / 2;
  return {
    x: point.x + (labelToRight ? 12 : -12),
    y: point.y + (point.y > VIEW_HEIGHT / 2 ? 16 : -10),
    anchor: labelToRight ? 'start' : 'end',
  };
}

function dimensionLabels(
  shape: ShapeKind,
  dimensions: Record<string, number>,
  vertices: readonly DesignPoint[],
  transform: PreviewTransform,
): ReactNode[] {
  const { scale, offsetX, offsetY, bounds } = transform;
  const left = bounds.minX * scale + offsetX;
  const right = bounds.maxX * scale + offsetX;
  const top = bounds.minY * scale + offsetY;
  const bottom = bounds.maxY * scale + offsetY;
  const centerX = (left + right) / 2;
  const centerY = (top + bottom) / 2;
  const labels: ReactNode[] = [];

  const add = (
    key: string,
    x: number,
    y: number,
    text: string,
    anchor: 'start' | 'middle' | 'end' = 'middle',
  ) => {
    labels.push(
      <text key={key} className="preview-dimension-label" x={x} y={y} textAnchor={anchor}>
        {text}
      </text>,
    );
  };

  switch (shape) {
    case 'rectangle':
      add('overall-width', centerX, Math.max(14, top - 14), `W ${formatDimension(dimensions.widthIn)} in`);
      add('overall-depth', Math.min(VIEW_WIDTH - 6, right + 10), centerY, `D ${formatDimension(dimensions.depthIn)} in`, 'start');
      break;
    case 'lShape': {
      const topEdgeStart = toScreen(vertices[0], transform);
      const topEdgeEnd = toScreen(vertices[1], transform);
      add('overall-width', centerX, Math.max(14, top - 14), `Overall W ${formatDimension(dimensions.overallWidthIn)} in`);
      add('overall-depth', Math.min(VIEW_WIDTH - 6, right + 10), centerY, `Overall D ${formatDimension(dimensions.overallDepthIn)} in`, 'start');
      add('leg-width', (topEdgeStart.x + topEdgeEnd.x) / 2, Math.max(14, topEdgeStart.y - 6), `leg W ${formatDimension(dimensions.legWidthIn)} in`);
      add('leg-depth', left + (right - left) * 0.25, Math.min(VIEW_HEIGHT - 10, bottom - 10), `leg D ${formatDimension(dimensions.legDepthIn)} in`);
      break;
    }
    case 'uShape': {
      const outerLeftTop = toScreen(vertices[0], transform);
      const innerLeftTop = toScreen(vertices[1], transform);
      const innerLeftOpening = toScreen(vertices[2], transform);
      const innerRightTop = toScreen(vertices[4], transform);
      const outerRightTop = toScreen(vertices[5], transform);
      const openingDepth = dimensions.overallDepthIn - dimensions.backDepthIn;

      add('overall-width', centerX, Math.min(VIEW_HEIGHT - 10, bottom + 18), `Overall W ${formatDimension(dimensions.overallWidthIn)} in`);
      add('overall-depth', Math.min(VIEW_WIDTH - 6, right + 10), centerY, `Overall D ${formatDimension(dimensions.overallDepthIn)} in`, 'start');
      add('left-leg-width', (outerLeftTop.x + innerLeftTop.x) / 2, Math.max(14, top - 8), `left ${formatDimension(dimensions.leftLegWidthIn)} in`);
      add('right-leg-width', (innerRightTop.x + outerRightTop.x) / 2, Math.max(14, top - 8), `right ${formatDimension(dimensions.rightLegWidthIn)} in`);
      add('opening-depth', innerLeftTop.x + 8, (innerLeftTop.y + innerLeftOpening.y) / 2, `open D ${formatDimension(openingDepth)} in`, 'start');
      add('back-depth', centerX, Math.min(VIEW_HEIGHT - 10, bottom - 10), `back D ${formatDimension(dimensions.backDepthIn)} in`);
      break;
    }
  }

  return labels;
}

export function CountertopPreview({ form }: { form: DesignFormState }) {
  const geometry = useMemo(() => getCountertopGeometry(form), [form]);
  const transform = useMemo(
    () => (geometry ? buildTransform(geometry.vertices) : null),
    [geometry],
  );

  const edges = useMemo(() => {
    const ids = edgeIds(form.shape);
    return ids.map(
      (id): EdgeSelection =>
        form.edges.find((edge) => edge.id === id) ?? {
          id,
          role: 'unclassified',
          profileId: null,
        },
    );
  }, [form]);

  const corners = useMemo(() => {
    const ids = cornerIds(form.shape);
    return ids.map(
      (id): CornerSelection =>
        form.corners.find((corner) => corner.id === id) ?? {
          id,
          role: 'unclassified',
          treatmentId: null,
        },
    );
  }, [form]);

  if (!geometry || !transform) {
    return (
      <section className="card preview-card">
        <div className="section-heading">
          <h2>Countertop preview</h2>
          <span className="muted">{SHAPE_LABELS[form.shape]}</span>
        </div>
        <p className="muted">Enter valid dimensions for this shape to see the preview.</p>
      </section>
    );
  }

  const polygonPoints = transform.points
    .map((point) => `${point.x.toFixed(2)},${point.y.toFixed(2)}`)
    .join(' ');

  return (
    <section className="card preview-card">
      <div className="section-heading">
        <h2>Countertop preview</h2>
        <span className="muted">{SHAPE_LABELS[form.shape]}</span>
      </div>

      <svg
        className="preview-svg"
        viewBox={`0 0 ${VIEW_WIDTH} ${VIEW_HEIGHT}`}
        role="img"
        aria-label={`${SHAPE_LABELS[form.shape]} countertop preview with canonical edge and corner IDs`}
      >
        <polygon className="preview-polygon" points={polygonPoints} />

        {edges.map((edge, index) => {
          const start = transform.points[index];
          const end = transform.points[(index + 1) % transform.points.length];
          const label = edgeLabelPoint(start, end);

          return (
            <g key={edge.id} className={`preview-edge preview-edge-${edge.role}`}>
              <title>{edgeTitle(edge)}</title>
              <line
                x1={start.x}
                y1={start.y}
                x2={end.x}
                y2={end.y}
                strokeDasharray={EDGE_DASH[edge.role]}
              />
              <text className="preview-edge-label" x={label.x} y={label.y} textAnchor="middle">
                {edge.id}
              </text>
            </g>
          );
        })}

        {corners.map((corner, index) => {
          const point = transform.points[index];
          const label = cornerLabelPoint(point);

          return (
            <g key={corner.id} className={`preview-corner preview-corner-${corner.role}`}>
              <title>{cornerTitle(corner)}</title>
              <circle cx={point.x} cy={point.y} r="5" />
              <text className="preview-corner-label" x={label.x} y={label.y} textAnchor={label.anchor}>
                {corner.id}
              </text>
            </g>
          );
        })}

        {dimensionLabels(form.shape, geometry.dimensions, geometry.vertices, transform)}
      </svg>

      <div className="preview-legend" aria-label="Preview legend">
        {EDGE_ROLES.map((role) => (
          <span key={role} className="legend-item">
            <i className={`legend-line legend-line-${role}`} aria-hidden="true" />
            {ROLE_LABELS[role]}
          </span>
        ))}
      </div>
      <p className="muted">Corner markers use the same colour key. Edge and corner labels are canonical backend IDs.</p>
    </section>
  );
}
