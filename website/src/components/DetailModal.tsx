import { useEffect, useState } from 'react';
import { GITHUB_REPO_URL, type OpenSpecItem } from '../data/luarepaksData';

export type ModalState =
  | { kind: 'closed' }
  | { kind: 'spec'; spec: OpenSpecItem }
  | { kind: 'download' }
  | { kind: 'license' };

interface DetailModalProps {
  state: ModalState;
  onClose: () => void;
}

const DOWNLOAD_SNIPPET = `# Build & run from source (.NET 8 SDK)
dotnet test LuaRepaks.sln
dotnet run --project src\\LuaRepaks\\LuaRepaks.csproj

# Package self-contained portable release (71.4 MB ZIP)
.\\build-portable.ps1
# -> dist\\LuaRepaks-win-x64-Portable.zip`;

function CopyableCodeBlock({ code }: { code: string }) {
  const [copied, setCopied] = useState(false);

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(code);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1800);
    } catch {
      // Fallback ignored in restricted contexts
    }
  };

  return (
    <div className="lr-modal-code-wrap">
      <pre className="lr-modal-code">{code}</pre>
      <button type="button" className="lr-modal-copy-btn" onClick={handleCopy}>
        {copied ? 'Copied ✓' : 'Copy'}
      </button>
    </div>
  );
}

export function DetailModal({ state, onClose }: DetailModalProps) {
  useEffect(() => {
    if (state.kind === 'closed') return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [state.kind, onClose]);

  if (state.kind === 'closed') return null;

  return (
    <div
      className="lr-modal-backdrop"
      role="dialog"
      aria-modal="true"
      onMouseDown={(e) => {
        if (e.target === e.currentTarget) onClose();
      }}
    >
      <div className="lr-modal">
        {state.kind === 'spec' && (
          <>
            <div className="lr-modal-head">
              <div>
                <p className="mono sm" style={{ opacity: 0.85 }}>
                  {state.spec.tag} · {state.spec.status}
                </p>
                <p className="md" style={{ fontWeight: 500, marginTop: '0.2rem' }}>
                  {state.spec.title}
                </p>
              </div>
              <button type="button" className="lr-modal-close" aria-label="Close" onClick={onClose}>
                ✕
              </button>
            </div>
            <div className="lr-modal-body">
              <p>{state.spec.summary}</p>
              <ul style={{ paddingLeft: '1.2rem', display: 'flex', flexDirection: 'column', gap: '0.45rem' }}>
                {state.spec.bullets.map((b) => (
                  <li key={b} style={{ fontSize: '0.96rem', lineHeight: 1.4 }}>
                    {b}
                  </li>
                ))}
              </ul>
              <CopyableCodeBlock code={state.spec.snippet} />
              <div className="lr-modal-actions">
                <a
                  href={state.spec.linkUrl}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="lr-btn-primary"
                >
                  {state.spec.linkLabel} →
                </a>
                <button type="button" className="lr-btn-outline" onClick={onClose}>
                  Close
                </button>
              </div>
            </div>
          </>
        )}

        {state.kind === 'download' && (
          <>
            <div className="lr-modal-head">
              <div>
                <p className="mono sm" style={{ opacity: 0.85 }}>
                  DESKTOP APP · PORTABLE WIN-X64
                </p>
                <p className="md" style={{ fontWeight: 500, marginTop: '0.2rem' }}>
                  Get LuaRepaks v2.0.0
                </p>
              </div>
              <button type="button" className="lr-modal-close" aria-label="Close" onClick={onClose}>
                ✕
              </button>
            </div>
            <div className="lr-modal-body">
              <p>
                LuaRepaks runs natively on Windows 10/11 (x64) with zero external runtime install required. Includes FitGirl Hybrid/Native integration, 5 Steam manifest providers, MonoTorrent 3.0.2, 7 dark themes, and 30 languages.
              </p>
              <CopyableCodeBlock code={DOWNLOAD_SNIPPET} />
              <div className="lr-modal-actions">
                <a
                  href={GITHUB_REPO_URL}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="lr-btn-primary"
                >
                  Open GitHub Releases →
                </a>
                <button type="button" className="lr-btn-outline" onClick={onClose}>
                  Close
                </button>
              </div>
            </div>
          </>
        )}

        {state.kind === 'license' && (
          <>
            <div className="lr-modal-head">
              <div>
                <p className="mono sm" style={{ opacity: 0.85 }}>
                  OPEN SOURCE LICENSE
                </p>
                <p className="md" style={{ fontWeight: 500, marginTop: '0.2rem' }}>
                  MIT License — Copyright (c) 2026 LuaTools
                </p>
              </div>
              <button type="button" className="lr-modal-close" aria-label="Close" onClick={onClose}>
                ✕
              </button>
            </div>
            <div className="lr-modal-body">
              <p className="sm">
                Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the &ldquo;Software&rdquo;), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, subject to preserving the copyright notice.
              </p>
              <p className="sm" style={{ opacity: 0.72 }}>
                THE SOFTWARE IS PROVIDED &ldquo;AS IS&rdquo;, WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED.
              </p>
              <div className="lr-modal-actions">
                <button type="button" className="lr-btn-primary" onClick={onClose}>
                  Understood
                </button>
              </div>
            </div>
          </>
        )}
      </div>
    </div>
  );
}
