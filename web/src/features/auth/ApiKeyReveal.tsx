import { useEffect, useRef } from "react";

import { CopyButton } from "./CopyButton";
import { authContent } from "./content";

const copy = authContent.reveal;

export function bashSnippet(origin: string, key: string): string {
  return `export ANTHROPIC_BASE_URL=${origin}\nexport ANTHROPIC_API_KEY=${key}`;
}

export function powershellSnippet(origin: string, key: string): string {
  return `$env:ANTHROPIC_BASE_URL = "${origin}"\n$env:ANTHROPIC_API_KEY = "${key}"`;
}

function Snippet({ id, label, text, copyLabel }: { id: string; label: string; text: string; copyLabel: string }) {
  const codeRef = useRef<HTMLPreElement>(null);
  return (
    <div className="key-reveal__snippet">
      <div className="key-reveal__snippet-header">
        <span className="key-reveal__snippet-label" id={id}>
          {label}
        </span>
        <CopyButton text={text} ariaLabel={copyLabel} fallbackTarget={codeRef} />
      </div>
      <pre ref={codeRef} className="key-reveal__code" aria-labelledby={id}>
        <code>{text}</code>
      </pre>
    </div>
  );
}

export interface ApiKeyRevealProps {
  heading: string;
  intro?: string;
  apiKey: string;
  doneLabel: string;
  /** The only way out of the reveal: the key is never shown again. */
  onDone(): void;
}

/**
 * One-time display of a new API key with copyable Claude Code snippets.
 * Takes focus on mount so screen readers land on it.
 */
export function ApiKeyReveal({ heading, intro, apiKey, doneLabel, onDone }: ApiKeyRevealProps) {
  const headingRef = useRef<HTMLHeadingElement>(null);
  const keyRef = useRef<HTMLInputElement>(null);
  const origin = window.location.origin;

  useEffect(() => {
    headingRef.current?.focus();
  }, []);

  return (
    <section className="key-reveal" aria-labelledby="key-reveal-heading">
      <h2 id="key-reveal-heading" ref={headingRef} className="key-reveal__heading" tabIndex={-1}>
        {heading}
      </h2>
      {intro ? <p className="key-reveal__intro">{intro}</p> : null}
      <p className="key-reveal__warning" role="note">
        {copy.warning}
      </p>
      <div className="field">
        <label className="field__label" htmlFor="key-reveal-value">
          {copy.keyLabel}
        </label>
        <div className="key-reveal__value-row">
          <input
            ref={keyRef}
            id="key-reveal-value"
            className="key-reveal__value"
            type="text"
            readOnly
            value={apiKey}
            spellCheck={false}
            autoComplete="off"
            onFocus={(event) => event.currentTarget.select()}
          />
          <CopyButton text={apiKey} ariaLabel={copy.copyKeyLabel} fallbackTarget={keyRef} />
        </div>
      </div>
      <h3 className="key-reveal__subheading">{copy.snippetsHeading}</h3>
      <Snippet id="key-reveal-bash" label={copy.bashLabel} text={bashSnippet(origin, apiKey)} copyLabel={copy.copyBashLabel} />
      <Snippet
        id="key-reveal-powershell"
        label={copy.powershellLabel}
        text={powershellSnippet(origin, apiKey)}
        copyLabel={copy.copyPowershellLabel}
      />
      <div className="key-reveal__actions">
        <button type="button" className="button button--primary" onClick={onDone}>
          {doneLabel}
        </button>
      </div>
    </section>
  );
}
