import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useMemo, useState } from 'react';
import { useParams } from 'react-router-dom';
import { getJob, saveDesign, type JobResponse, type Material } from '../api';
import { CountertopPreview } from '../components/CountertopPreview';
import { DesignForm } from '../components/DesignForm';
import { QuoteStatus } from '../components/QuoteStatus';
import {
  MATERIALS,
  buildDesignPayload,
  createEmptyDesign,
  parseDesignToForm,
  validateDesignForm,
  type DesignFormState,
} from '../lib/design';

interface EditorState {
  jobId: number;
  form: DesignFormState;
  material: Material;
  touched: boolean;
}

function normalizeForCompare(form: DesignFormState, material: Material): string | null {
  const errors = validateDesignForm(form);
  if (errors.length > 0) {
    return null;
  }

  try {
    return JSON.stringify({
      material,
      design: buildDesignPayload(form),
    });
  } catch {
    return null;
  }
}

function editorCompare(form: DesignFormState, material: Material): string {
  return (
    normalizeForCompare(form, material) ??
    JSON.stringify({ material, form })
  );
}

function savedEditorCompare(job: JobResponse): string {
  const parsed = job.design ? parseDesignToForm(job.design) : null;
  if (parsed) {
    return editorCompare(parsed, job.material);
  }

  return JSON.stringify({ material: job.material, form: null, design: job.design });
}

export function JobPage() {
  const rawId = useParams().id;
  const id = Number(rawId);
  const hasValidId = Number.isInteger(id) && id > 0;
  const queryClient = useQueryClient();
  const { data: job, error } = useQuery({
    queryKey: ['jobs', id],
    queryFn: () => getJob(id),
    enabled: hasValidId,
  });
  const [editor, setEditor] = useState<EditorState | null>(null);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [saveSuccess, setSaveSuccess] = useState(false);

  useEffect(() => {
    if (!job) {
      return;
    }

    setEditor((current) => {
      // Preserve genuine unsaved edits across background refetches for the same job.
      if (current?.jobId === job.id) {
        return current;
      }

      return {
        jobId: job.id,
        form: parseDesignToForm(job.design) ?? createEmptyDesign('rectangle'),
        material: job.material,
        touched: false,
      };
    });
  }, [job]);

  const dirty = useMemo(() => {
    if (!job || !editor || !editor.touched) {
      return false;
    }

    return editorCompare(editor.form, editor.material) !== savedEditorCompare(job);
  }, [editor, job]);

  const saveMutation = useMutation({
    mutationFn: async () => {
      if (!job || !editor) {
        throw new Error('Job is not ready.');
      }

      const errors = validateDesignForm(editor.form);
      if (errors.length > 0) {
        throw new Error(errors.join(' '));
      }

      const design = buildDesignPayload(editor.form);
      return saveDesign(job.id, {
        customerName: job.customerName,
        material: editor.material,
        design,
      });
    },
    onSuccess: (savedJob) => {
      queryClient.setQueryData(['jobs', savedJob.id], savedJob);
      queryClient.invalidateQueries({ queryKey: ['jobs'] });

      setEditor({
        jobId: savedJob.id,
        form: parseDesignToForm(savedJob.design) ?? createEmptyDesign('rectangle'),
        material: savedJob.material,
        touched: false,
      });
      setSaveError(null);
      setSaveSuccess(true);
    },
    onError: (mutationError) => {
      setSaveSuccess(false);
      setSaveError(mutationError instanceof Error ? mutationError.message : 'Save failed.');
    },
  });

  if (!hasValidId) {
    return (
      <section className="card">
        <h1>Job not found</h1>
        <p className="errors">The job ID in the URL is invalid. Please open a job from the jobs list.</p>
      </section>
    );
  }

  if (error) return <p className="errors">{error.message}</p>;
  if (!job || !editor) return <p>Loading…</p>;

  const localErrors = validateDesignForm(editor.form);
  const canSave = dirty && !saveMutation.isPending && localErrors.length === 0;

  const handleSave = () => {
    setSaveError(null);
    setSaveSuccess(false);

    const errors = validateDesignForm(editor.form);
    if (errors.length > 0) {
      setSaveError(`Cannot save: ${errors.join(' ')}`);
      return;
    }

    saveMutation.mutate();
  };

  const updateEditor = (next: EditorState) => {
    setSaveSuccess(false);
    setSaveError(null);
    setEditor({ ...next, touched: true });
  };

  return (
    <>
      <h1>{job.customerName}</h1>

      <section className="card job-details-card">
        <div className="section-heading">
          <h2>Job details</h2>
          <span className="muted">Customer: {job.customerName}</span>
        </div>
        <label className="field material-field">
          <span>Material</span>
          <select
            value={editor.material}
            onChange={(event) =>
              updateEditor({ ...editor, material: event.target.value as Material })
            }
          >
            {MATERIALS.map((material) => (
              <option key={material} value={material}>
                {material}
              </option>
            ))}
          </select>
        </label>
      </section>

      <section className="card save-card">
        <div className="section-heading">
          <h2>Save design</h2>
          <span className={dirty ? 'status-pill status-pill-dirty' : 'status-pill status-pill-saved'}>
            {dirty ? 'Unsaved changes' : 'Saved'}
          </span>
        </div>

        <p className="muted">
          Save sends only customer name, material, and design to the backend. Quote status is
          returned by the backend after save.
        </p>

        <div className="save-actions">
          <button type="button" className="button" onClick={handleSave} disabled={!canSave}>
            {saveMutation.isPending ? 'Saving…' : 'Save design'}
          </button>
          {!dirty && !saveMutation.isPending && !job.design && !editor.touched && (
            <span className="muted">No design saved yet. Make a valid change to enable saving.</span>
          )}
          {!dirty && !saveMutation.isPending && (job.design || editor.touched) && (
            <span className="muted">No unsaved changes.</span>
          )}
        </div>

        {saveMutation.isPending && <p className="muted">Saving design to backend…</p>}
        {saveSuccess && !dirty && (
          <p className="success-message">Design saved. Quote status updated from backend response.</p>
        )}
        {saveError && <p className="errors">{saveError}</p>}
        {localErrors.length > 0 && !saveMutation.isPending && (
          <p className="muted">Resolve local design validation issues before saving.</p>
        )}
      </section>

      <div className="design-layout">
        <DesignForm
          form={editor.form}
          onChange={(form) => updateEditor({ ...editor, form })}
        />
        <CountertopPreview form={editor.form} />
      </div>

      <QuoteStatus job={job} dirty={dirty} />
    </>
  );
}
