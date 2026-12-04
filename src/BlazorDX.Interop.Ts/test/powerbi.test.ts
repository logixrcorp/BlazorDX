// dx-powerbi.js (BlazorDX.Integrations.PowerBI's wrapper) under jsdom, against a fake window.powerbi:
// embed() settles when the report renders or reports an error, which is what clears DxPowerBiReport's
// loading text. The real SDK and the demo's stub run in a browser in PowerBiEmbedE2ETests.

import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { embed } from "../../BlazorDX.Integrations.PowerBI/wwwroot/dx-powerbi.js";

type Handler = () => void;
type PowerBiWindow = { powerbi?: unknown };

let handlers: Record<string, Handler>;
const config = JSON.stringify({ embedUrl: "https://example.test/embed", embedToken: "token", reportId: "r1" });
const tick = () => new Promise((resolve) => setTimeout(resolve, 0));
const state = () => document.getElementById("pbi")?.getAttribute("data-dx-powerbi-state");

describe("dx-powerbi embed", () => {
  beforeEach(() => {
    handlers = {};
    document.body.innerHTML = `<div id="pbi"></div>`;
    (window as PowerBiWindow).powerbi = {
      embed: () => ({ on: (name: string, cb: Handler) => { handlers[name] = cb; } }),
      reset: () => {},
    };
  });

  afterEach(() => {
    (window as PowerBiWindow).powerbi = undefined;
    document.body.innerHTML = "";
  });

  it("resolves once the report has rendered, not when embed() returns or the report loads", async () => {
    let settled = false;
    const pending = embed("pbi", config).then(() => { settled = true; });
    await tick();
    handlers.loaded();
    await tick();
    expect(settled).toBe(false);

    handlers.rendered();
    await pending;
    expect(state()).toBe("rendered");
  });

  it("rejects when the report reports an error before it renders", async () => {
    const pending = embed("pbi", config);
    await tick();
    handlers.error();

    await expect(pending).rejects.toThrow("error");
    expect(state()).toBe("error");
  });
});
