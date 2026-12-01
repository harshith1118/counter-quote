import { useMemo } from 'react';
import type {
  CornerRole,
  CornerTreatment,
  DesignObject,
  DimensionKey,
  EdgeProfile,
  EdgeRole,
  ShapeKind,
} from '../api';
import {
  CORNER_ROLES,
  CORNER_TREATMENTS,
  EDGE_PROFILES,
  EDGE_ROLES,
  SHAPES,
  SHAPE_METADATA,
  buildDesignPayload,
  createEmptyDesign,
  validateDesignForm,
  type DesignFormState,
} from '../lib/design';

type SelectionRole = EdgeRole | CornerRole;

interface DesignFormProps {
  form: DesignFormState;
  onChange: (form: DesignFormState) => void;
}

const SHAPE_LABELS: Record<ShapeKind, string> = {
  rectangle: 'Rectangle',
  lShape: 'L-shape',
  uShape: 'U-shape',
};

const DIMENSION_LABELS: Record<DimensionKey, string> = {
  widthIn: 'Width',
  depthIn: 'Depth',
  overallWidthIn: 'Overall width',
  overallDepthIn: 'Overall depth',
  legDepthIn: 'Leg depth',
  legWidthIn: 'Leg width',
  backDepthIn: 'Back depth',
  leftLegWidthIn: 'Left leg width',
  rightLegWidthIn: 'Right leg width',
};

const ROLE_LABELS: Record<SelectionRole, string> = {
  wall: 'Wall',
  none: 'None',
  finish: 'Finish',
  unclassified: 'Unclassified',
};

const EDGE_POSITIONS: Record<ShapeKind, readonly string[]> = {
  rectangle: ['top', 'right', 'bottom', 'left'],
  lShape: ['top of right leg', 'right side', 'bottom', 'left side', 'inner horizontal', 'inner vertical'],
  uShape: ['left top', 'inner left', 'opening', 'inner right', 'right top', 'right outer', 'bottom', 'left outer'],
};

const CORNER_POSITIONS: Record<ShapeKind, readonly string[]> = {
  rectangle: ['top-left', 'top-right', 'bottom-right', 'bottom-left'],
  lShape: ['top of right leg', 'top-right', 'bottom-right', 'bottom-left', 'inner left', 'inner corner'],
  uShape: [
    'outer top-left',
    'inner left top',
    'inner left bottom',
    'inner right bottom',
    'inner right top',
    'outer top-right',
    'bottom-right',
    'bottom-left',
  ],
};

export function DesignForm({ form, onChange }: DesignFormProps) {
  const validation = useMemo(() => {
    const errors = validateDesignForm(form);
    let design: DesignObject | null = null;

    if (errors.length === 0) {
      try {
        design = buildDesignPayload(form);
      } catch (error) {
        errors.push(error instanceof Error ? error.message : 'Invalid design.');
      }
    }

    return { errors, design };
  }, [form]);

  const unclassifiedEdgeCount = form.edges.filter((edge) => edge.role === 'unclassified').length;
  const unclassifiedCornerCount = form.corners.filter(
    (corner) => corner.role === 'unclassified',
  ).length;
  const sinkError = validation.errors.find((error) => error.startsWith('Sink cutout count'));

  const errorForDimension = (key: DimensionKey) =>
    validation.errors.find((error) => error.startsWith(`${key} `));

  const handleShapeChange = (shape: ShapeKind) => {
    // createEmptyDesign resets selections to the new canonical IDs.
    const next = createEmptyDesign(shape);

    // Preserve values only where the exact dimension key is shared by both shapes.
    for (const key of SHAPE_METADATA[shape].dimensionKeys) {
      if (Object.prototype.hasOwnProperty.call(form.dimensions, key)) {
        next.dimensions[key] = form.dimensions[key];
      }
    }

    next.sinkCutouts = { count: form.sinkCutouts.count };
    onChange(next);
  };

  const handleDimensionChange = (key: DimensionKey, value: string) => {
    onChange({
      ...form,
      dimensions: { ...form.dimensions, [key]: value },
    });
  };

  const handleSinkCountChange = (value: string) => {
    onChange({
      ...form,
      sinkCutouts: { count: value },
    });
  };

  const handleEdgeRole = (id: string, role: EdgeRole) => {
    onChange({
      ...form,
      edges: form.edges.map((edge) => {
        if (edge.id !== id) {
          return edge;
        }

        const profileId =
          role === 'finish'
            ? edge.profileId && EDGE_PROFILES.includes(edge.profileId)
              ? edge.profileId
              : EDGE_PROFILES[0]
            : null;

        return { ...edge, role, profileId };
      }),
    });
  };

  const handleEdgeProfile = (id: string, profileId: EdgeProfile) => {
    onChange({
      ...form,
      edges: form.edges.map((edge) =>
        edge.id === id && edge.role === 'finish' ? { ...edge, profileId } : edge,
      ),
    });
  };

  const handleCornerRole = (id: string, role: CornerRole) => {
    onChange({
      ...form,
      corners: form.corners.map((corner) => {
        if (corner.id !== id) {
          return corner;
        }

        const treatmentId =
          role === 'finish'
            ? corner.treatmentId && CORNER_TREATMENTS.includes(corner.treatmentId)
              ? corner.treatmentId
              : CORNER_TREATMENTS[0]
            : null;

        return { ...corner, role, treatmentId };
      }),
    });
  };

  const handleCornerTreatment = (id: string, treatmentId: CornerTreatment) => {
    onChange({
      ...form,
      corners: form.corners.map((corner) =>
        corner.id === id && corner.role === 'finish' ? { ...corner, treatmentId } : corner,
      ),
    });
  };

  return (
    <section className="card design-card">
      <div className="section-heading">
        <h2>Countertop design</h2>
        <span className="muted">Dimensions in inches</span>
      </div>

      <div className="design-form">
        <label className="field">
          <span>Shape</span>
          <select value={form.shape} onChange={(event) => handleShapeChange(event.target.value as ShapeKind)}>
            {SHAPES.map((shape) => (
              <option key={shape} value={shape}>
                {SHAPE_LABELS[shape]}
              </option>
            ))}
          </select>
        </label>

        <fieldset className="field-group">
          <legend>Dimensions</legend>
          <div className="dimension-grid">
            {SHAPE_METADATA[form.shape].dimensionKeys.map((key) => {
              const error = errorForDimension(key);
              return (
                <label className="field" key={key}>
                  <span>{DIMENSION_LABELS[key]} (in)</span>
                  <input
                    type="text"
                    inputMode="decimal"
                    autoComplete="off"
                    value={form.dimensions[key] ?? ''}
                    aria-invalid={Boolean(error)}
                    onChange={(event) => handleDimensionChange(key, event.target.value)}
                  />
                  {error && <span className="field-error">{error}</span>}
                </label>
              );
            })}
          </div>
        </fieldset>

        <fieldset className="field-group">
          <legend>Sink cutouts</legend>
          <label className="field">
            <span>Number of sinks</span>
            <input
              type="text"
              inputMode="numeric"
              autoComplete="off"
              value={form.sinkCutouts.count}
              aria-invalid={Boolean(sinkError)}
              onChange={(event) => handleSinkCountChange(event.target.value)}
            />
            {sinkError && <span className="field-error">{sinkError}</span>}
          </label>
        </fieldset>

        <fieldset className="field-group">
          <legend>Edges ({form.edges.length})</legend>
          <div className="selection-list">
            {form.edges.map((edge, index) => (
              <div className="selection-row" key={edge.id}>
                <div className="selection-identity">
                  <strong>{edge.id}</strong>
                  <span>{EDGE_POSITIONS[form.shape][index] ?? 'see preview'}</span>
                </div>
                <label className="field compact">
                  <span>Role</span>
                  <select
                    value={edge.role}
                    onChange={(event) => handleEdgeRole(edge.id, event.target.value as EdgeRole)}
                  >
                    {EDGE_ROLES.map((role) => (
                      <option key={role} value={role}>
                        {ROLE_LABELS[role]}
                      </option>
                    ))}
                  </select>
                </label>
                {edge.role === 'finish' && (
                  <label className="field compact">
                    <span>Profile</span>
                    <select
                      value={edge.profileId ?? EDGE_PROFILES[0]}
                      onChange={(event) => handleEdgeProfile(edge.id, event.target.value as EdgeProfile)}
                    >
                      {EDGE_PROFILES.map((profile) => (
                        <option key={profile} value={profile}>
                          {profile}
                        </option>
                      ))}
                    </select>
                  </label>
                )}
              </div>
            ))}
          </div>
        </fieldset>

        <fieldset className="field-group">
          <legend>Corners ({form.corners.length})</legend>
          <div className="selection-list">
            {form.corners.map((corner, index) => (
              <div className="selection-row" key={corner.id}>
                <div className="selection-identity">
                  <strong>{corner.id}</strong>
                  <span>{CORNER_POSITIONS[form.shape][index] ?? 'see preview'}</span>
                </div>
                <label className="field compact">
                  <span>Role</span>
                  <select
                    value={corner.role}
                    onChange={(event) => handleCornerRole(corner.id, event.target.value as CornerRole)}
                  >
                    {CORNER_ROLES.map((role) => (
                      <option key={role} value={role}>
                        {ROLE_LABELS[role]}
                      </option>
                    ))}
                  </select>
                </label>
                {corner.role === 'finish' && (
                  <label className="field compact">
                    <span>Treatment</span>
                    <select
                      value={corner.treatmentId ?? CORNER_TREATMENTS[0]}
                      onChange={(event) =>
                        handleCornerTreatment(corner.id, event.target.value as CornerTreatment)
                      }
                    >
                      {CORNER_TREATMENTS.map((treatment) => (
                        <option key={treatment} value={treatment}>
                          {treatment}
                        </option>
                      ))}
                    </select>
                  </label>
                )}
              </div>
            ))}
          </div>
        </fieldset>

        <div className={`validation-summary${validation.design ? ' validation-ready' : ''}`}>
          <strong>
            {validation.design ? 'Design passes local checks' : 'Design needs attention'}
          </strong>
          {validation.errors.length > 0 && (
            <ul className="validation-list">
              {validation.errors.map((error, index) => (
                <li key={`${index}-${error}`}>{error}</li>
              ))}
            </ul>
          )}
          <p className="muted">
            {unclassifiedEdgeCount} edge(s) and {unclassifiedCornerCount} corner(s) are unclassified.
            They remain marked for review and are not presented as completed selections.
          </p>
        </div>
      </div>
    </section>
  );
}
