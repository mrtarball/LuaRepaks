import { useEffect, useState } from 'react';
import {
  GITHUB_LATEST_EXE_URL,
  GITHUB_LATEST_RELEASE_API,
  GITHUB_LATEST_SETUP_URL,
  GITHUB_LATEST_ZIP_URL,
  GITHUB_RELEASES_URL,
  GITHUB_REPO_URL,
  type OpenSpecItem,
} from '../data/luarepaksData';
import { DownloadIcon, GitHubIcon } from './DitherIcons';

export type ModalState =
  | { kind: 'closed' }
  | { kind: 'spec'; spec: OpenSpecItem }
  | { kind: 'download' }
  | { kind: 'license' };

interface DetailModalProps {
  state: ModalState;
  onClose: () => void;
}

interface ReleaseDownloadInfo {
  tag: string;
  setupName: string;
  setupUrl: string;
  setupSize: string;
  exeUrl: string;
  exeSize: string;
  zipUrl: string;
  zipSize: string;
  releasePageUrl: string;
}

const DEFAULT_RELEASE_INFO: ReleaseDownloadInfo = {
  tag: 'v2.0.0',
  setupName: 'LuaRepaks-Setup-v2.0.0-x64.exe',
  setupUrl: GITHUB_LATEST_SETUP_URL,
  setupSize: '6.5 MB',
  exeUrl: GITHUB_LATEST_EXE_URL,
  exeSize: '73.6 MB',
  zipUrl: GITHUB_LATEST_ZIP_URL,
  zipSize: '68.2 MB',
  releasePageUrl: GITHUB_RELEASES_URL,
};

let cachedReleaseInfo: ReleaseDownloadInfo | null = null;

function formatMiB(bytes: number): string {
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

const DOWNLOAD_SNIPPET = `# Build & run from source (.NET 8 SDK)
dotnet test LuaRepaks.sln
dotnet run --project src\\LuaRepaks\\LuaRepaks.csproj

# Package self-contained portable release
.\\build-portable.ps1
# -> dist\\LuaRepaks.exe & dist\\LuaRepaks-win-x64-Portable.zip`;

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
  const [releaseInfo, setReleaseInfo] = useState<ReleaseDownloadInfo>(
    () => cachedReleaseInfo ?? DEFAULT_RELEASE_INFO,
  );

  useEffect(() => {
    if (state.kind === 'closed') return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [state.kind, onClose]);

  useEffect(() => {
    if (state.kind !== 'download' || cachedReleaseInfo) return;
    let active = true;

    fetch(GITHUB_LATEST_RELEASE_API, {
      headers: { Accept: 'application/vnd.github+json' },
    })
      .then((res) => (res.ok ? res.json() : null))
      .then(
        (
          data: {
            tag_name?: string;
            html_url?: string;
            assets?: Array<{
              name?: string;
              size?: number;
              browser_download_url?: string;
            }>;
          } | null,
        ) => {
          if (!active || !data) return;
          const assets = Array.isArray(data.assets) ? data.assets : [];
          const setupAsset = assets.find((a) => {
            const lower = a.name?.toLowerCase() ?? '';
            return lower.endsWith('.exe') && lower.includes('setup');
          });
          const exeAsset = assets.find((a) => {
            const lower = a.name?.toLowerCase() ?? '';
            return lower === 'luarepaks.exe' || (lower.endsWith('.exe') && !lower.includes('setup'));
          });
          const zipAsset = assets.find((a) => a.name?.toLowerCase().endsWith('.zip'));

          const next: ReleaseDownloadInfo = {
            tag: data.tag_name || DEFAULT_RELEASE_INFO.tag,
            setupName: setupAsset?.name || DEFAULT_RELEASE_INFO.setupName,
            setupUrl: setupAsset?.browser_download_url || DEFAULT_RELEASE_INFO.setupUrl,
            setupSize:
              typeof setupAsset?.size === 'number'
                ? formatMiB(setupAsset.size)
                : DEFAULT_RELEASE_INFO.setupSize,
            exeUrl: exeAsset?.browser_download_url || DEFAULT_RELEASE_INFO.exeUrl,
            exeSize:
              typeof exeAsset?.size === 'number'
                ? formatMiB(exeAsset.size)
                : DEFAULT_RELEASE_INFO.exeSize,
            zipUrl: zipAsset?.browser_download_url || DEFAULT_RELEASE_INFO.zipUrl,
            zipSize:
              typeof zipAsset?.size === 'number'
                ? formatMiB(zipAsset.size)
                : DEFAULT_RELEASE_INFO.zipSize,
            releasePageUrl: data.html_url || DEFAULT_RELEASE_INFO.releasePageUrl,
          };
          cachedReleaseInfo = next;
          setReleaseInfo(next);
        },
      )
      .catch(() => {
        // Keep instant fallback URLs pointing to GitHub releases/latest/download
      });

    return () => {
      active = false;
    };
  }, [state.kind]);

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
                {state.spec.isDownload ? (
                  <>
                    <a
                      href={state.spec.linkUrl}
                      download="LuaRepaks.exe"
                      className="lr-btn-primary"
                    >
                      <DownloadIcon />
                      <span>{state.spec.linkLabel}</span>
                    </a>
                    <a
                      href={GITHUB_REPO_URL}
                      target="_blank"
                      rel="noopener noreferrer"
                      className="lr-btn-outline"
                    >
                      <GitHubIcon size={16} />
                      <span>View on GitHub</span>
                    </a>
                  </>
                ) : (
                  <a
                    href={state.spec.linkUrl}
                    target="_blank"
                    rel="noopener noreferrer"
                    className="lr-btn-primary"
                  >
                    {state.spec.linkLabel} →
                  </a>
                )}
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
                  GITHUB RELEASES · WIN-X64 · {releaseInfo.tag.toUpperCase()}
                </p>
                <p className="md" style={{ fontWeight: 500, marginTop: '0.2rem' }}>
                  Download LuaRepaks {releaseInfo.tag}
                </p>
              </div>
              <button type="button" className="lr-modal-close" aria-label="Close" onClick={onClose}>
                ✕
              </button>
            </div>
            <div className="lr-modal-body">
              <p>
                Install as a native Windows app via the Setup Wizard (auto-installs .NET 8.0 &amp; VC++ runtimes, shortcuts, and startup options) or run the self-contained portable build.
              </p>

              <div className="lr-dl-assets">
                <a
                  href={releaseInfo.setupUrl}
                  download={releaseInfo.setupName}
                  className="lr-dl-card is-primary"
                >
                  <div className="lr-dl-card-meta">
                    <span className="lr-dl-card-title">{releaseInfo.setupName}</span>
                    <span className="lr-dl-card-sub">
                      Recommended Setup Wizard · Auto .NET 8 + Startup · {releaseInfo.setupSize}
                    </span>
                  </div>
                  <span className="lr-dl-card-cta">
                    <DownloadIcon />
                    <span>Download Setup</span>
                  </span>
                </a>

                <a
                  href={releaseInfo.exeUrl}
                  download="LuaRepaks.exe"
                  className="lr-dl-card"
                >
                  <div className="lr-dl-card-meta">
                    <span className="lr-dl-card-title">LuaRepaks.exe</span>
                    <span className="lr-dl-card-sub">
                      Portable single-file executable (self-contained) · {releaseInfo.exeSize}
                    </span>
                  </div>
                  <span className="lr-dl-card-cta">
                    <DownloadIcon />
                    <span>Portable .exe</span>
                  </span>
                </a>

                <a
                  href={releaseInfo.zipUrl}
                  download="LuaRepaks-win-x64-Portable.zip"
                  className="lr-dl-card"
                >
                  <div className="lr-dl-card-meta">
                    <span className="lr-dl-card-title">LuaRepaks-win-x64-Portable.zip</span>
                    <span className="lr-dl-card-sub">
                      Full portable bundle (all 29 language packs) · {releaseInfo.zipSize}
                    </span>
                  </div>
                  <span className="lr-dl-card-cta">
                    <DownloadIcon />
                    <span>Download .zip</span>
                  </span>
                </a>
              </div>

              <CopyableCodeBlock code={DOWNLOAD_SNIPPET} />

              <div className="lr-modal-actions">
                <a
                  href={releaseInfo.releasePageUrl}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="lr-btn-outline"
                >
                  Release Notes →
                </a>
                <a
                  href={GITHUB_REPO_URL}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="lr-btn-outline"
                >
                  <GitHubIcon size={16} />
                  <span>GitHub Repo</span>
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
