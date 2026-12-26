# Prototype Workspace

## Start

Open baseplate/index.html in a desktop browser. It works as a local file and does not require Visual Studio, Node.js, a web server, or external dependencies.

## Structure

~~~text
prototypes/
  README.md
  baseplate/
    index.html
    baseplate.css
    baseplate.js
    registry.js
  experiments/
    node-field/
      index.html
    blank-surface/
      index.html
~~~

- **baseplate/** is the workbench shell. Keep experiment-specific behavior out of it.
- **experiments/** contains independent prototype pages.
- Each experiment runs in its own sandboxed iframe. One experiment should not alter another experiment's state or source.
- Observations and approval flags are stored locally by the browser. Export observations from the Baseplate before clearing browser data.

## Add an experiment

1. Create a folder under experiments/.
2. Add a standalone index.html with its own CSS and JavaScript. Avoid importing production application code.
3. Add one entry to baseplate/registry.js with a unique ID, title, category, status, description, tags, and a relative src.
4. Open or reload the Baseplate and select the new experiment.

Do not put a prototype's CSS or JavaScript in the Baseplate shell unless it is genuinely shared workbench functionality.

## Testing workflow

1. **Explore:** build a single idea in its own experiment.
2. **Test:** use the Baseplate stage controls and record observations against that experiment.
3. **Revise:** keep changing the isolated experiment until its behavior and visual design are acceptable.
4. **Approve:** use “Approve for assembly” only after the experiment passes its agreed checks. This status is a local planning marker; it does not merge or copy code.
5. **Assemble:** only after individual approvals, create a separate integrated prototype that combines the accepted ideas. Test interactions between features there.
6. **Implement:** move from the integrated prototype into the real application only after the integrated version is approved.

## Testing discipline

For interaction-heavy ideas, test normal use, edge cases, dense data, resize behavior, and camera/navigation interactions. Keep actual data relationships separate from visual positioning. Record known limitations in the prototype's description or in exported observations.

The Baseplate is an experiment manager, not the finished Control Nodes application.
