import { Focusable, useScreenIds } from '../design/components';
import { useAnnounce } from './context';

/** Before the service's first answer, and whenever it stops answering. */
export function Boot({ lost, error, leave }: { lost: boolean; error: string; leave: () => void }) {
  const ids = useScreenIds();
  useAnnounce(lost ? "No answer. The sync engine isn't responding." : 'Starting. Getting ready.');
  return (
    <section className="screen" aria-labelledby={ids.title} aria-describedby={ids.lead}>
      <div className="centre">
        {lost ? (
          <>
            <div className="eyebrow bad">No answer</div>
            <h2 id={ids.title}>The sync engine isn't responding.</h2>
            <p className="lead" id={ids.lead}>
              {error || 'It did not answer.'} This keeps trying, and your lights follow the picture meanwhile. If it stays like this, restart
              the TV by holding the power button.
            </p>
            <Focusable focusId="close" autoFocusHere className="btn quiet" onClick={leave}>Close</Focusable>
          </>
        ) : (
          <>
            <div className="eyebrow"><i className="spinner" />Starting</div>
            <h2 id={ids.title}>Getting ready…</h2>
            <p className="lead" id={ids.lead}>Waking the sync engine. This takes a few seconds the first time.</p>
          </>
        )}
      </div>
    </section>
  );
}
