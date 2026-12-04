// DocFX runs this after it builds each API page's model (docfx.json lists this folder as a template).
// The page's meta description is its summary with the tags stripped. A <see cref> is still an empty
// <xref> there, so the sentence lost the name ("It inherits all behavior from  and only supplies
// markup"). This writes the description again with each such reference's short name in its place.

const entities = { "&lt;": "<", "&gt;": ">", "&quot;": '"', "&#39;": "'", "&amp;": "&" };

// "BlazorDX.Primitives.DataGridPrimitive%601" -> "DataGridPrimitive"; a method loses its parameter list.
const shortName = (uid) => {
  const id = uid.replace(/%60/g, "`").split("(")[0];
  return id.slice(id.lastIndexOf(".") + 1).split("`")[0];
};

const describe = (summary) =>
  summary
    .replace(/<xref\b[^>]*\bhref="([^"]*)"[^>]*>\s*<\/xref>/g, (_, uid) => shortName(uid))
    .replace(/<[^>]*>/g, "")
    .replace(/&(lt|gt|quot|#39|amp);/g, (e) => entities[e])
    .replace(/\s+/g, " ")
    .trim();

exports.preTransform = (model) => model;

exports.postTransform = (model) => {
  const text = typeof model.summary === "string" ? describe(model.summary) : "";
  if (text) {
    model.description = text;
  }
  return model;
};

// Self-check, run by hand: node docs/apidocs/template/ManagedReference.extension.js (DocFX never runs it).
if (typeof module !== "undefined" && typeof require !== "undefined" && require.main === module) {
  const assert = require("node:assert");
  const summary =
    '<p>It inherits from <xref href="BlazorDX.Primitives.DataGridPrimitive%601" data-throw-if-not-resolved="false"></xref>' +
    ' and calls <xref href="BlazorDX.X.Run(System.String)" data-throw-if-not-resolved="false"></xref>,\n' +
    ' Blazor&#39;s <code>List&lt;T&gt;</code>.</p>';
  assert.strictEqual(
    exports.postTransform({ summary }).description,
    "It inherits from DataGridPrimitive and calls Run, Blazor's List<T>.",
  );
  assert.strictEqual(exports.postTransform({}).description, undefined);
  console.log("ok");
}
