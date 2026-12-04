# syntax=docker/dockerfile:1
#
# BlazorDX demo + docs showcase (the public face of blazordx.com).
#
# The build is multi-toolchain because building the app also:
#   - compiles the Rust compute crate to wasm32   (cargo)
#   - bundles the TypeScript DOM bridge to ESM     (node + esbuild)
#   - publishes the Blazor WebAssembly client       (.NET SDK + wasm-tools)
# A Release publish natively relinks the WASM runtime (wasm-ld / wasm-opt), which needs the
# `wasm-tools` workload. AOT (per-method) is left OFF for a faster build; the showcase is fully
# functional. To ship the AOT build, publish with -p:EnableAot=true (expect a long compile).

# ---- Build stage ------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:8c6edfb26c85153f236d26efebd9ad349aec403583f343f201ee67838b23658d AS build

# Node.js 22 (esbuild bundling) + Rust (wasm32 compute kernel). build-essential (gcc + a
# linker) is needed to build/link Rust *build scripts* on the host triple — GitHub Actions'
# ubuntu-latest runner ships gcc preinstalled, which is why a missing one never showed up in
# CI, only in a `docker build` from this minimal SDK base image.
# Node 22, not 20: jsdom (a devDependency of the TS interop bridge) requires Node
# ^22.22.2 || ^24.15.0 || >=26.0.0 as of jsdom 30 — Node 20 only produced non-fatal
# EBADENGINE warnings, not a hard failure, but that's an unenforced coincidence, not a
# supported combination.
# Both are downloaded by version and checked against their projects' published SHA-256, not piped
# from an install script, so one commit always builds with the same Node and rustup
# (PLAT-53). Bump the version and checksum together.
# python3 is for the wasm-tools publish's emcc; NodeSource's nodejs package used to pull it in.
# ponytail: x64 only; an arm64 build needs its own two downloads here.
ADD --checksum=sha256:1084aa36196bba4c3a5e69a1ee388a6e4ff729dad09445fbcd434b28fe3c24af \
    https://nodejs.org/dist/v22.23.3/node-v22.23.3-linux-x64.tar.gz /tmp/node.tar.gz
ADD --checksum=sha256:dda7234360b7f578ca8b0ddcb80145646fa61a67c1720a5abc7051b35c9fcb71 --chmod=755 \
    https://static.rust-lang.org/rustup/archive/1.29.1/x86_64-unknown-linux-gnu/rustup-init /tmp/rustup-init
RUN apt-get update \
 && apt-get install -y --no-install-recommends ca-certificates build-essential python3 \
 && tar -xzf /tmp/node.tar.gz -C /usr/local --strip-components=1 --no-same-owner \
 && /tmp/rustup-init -y --profile minimal \
 && rm -rf /var/lib/apt/lists/* /tmp/node.tar.gz /tmp/rustup-init
ENV PATH="/root/.cargo/bin:${PATH}"
RUN rustup target add wasm32-unknown-unknown

# wasm-tools: the emscripten/wasm-opt toolchain a Release WASM publish relinks against.
RUN dotnet workload install wasm-tools

WORKDIR /src
COPY . .

# Build the native tier explicitly into the interop static-asset folder. The in-build
# MSBuild targets degrade to a *warning* if cargo/esbuild don't run, which silently ships an
# image missing the wasm/JS the components import at runtime (the prod 404s). Doing it here
# fails the image build loudly instead, and guarantees the assets exist before publish.
# The interop asset folder isn't in the build context (.dockerignore strips its only files,
# the generated wasm/JS, leaving an empty dir Docker omits), so create it before writing.
# dx_grid is BlazorDX.Compute.Rust, the grid compute kernel. (dx_security, the ephemeral
# chat conduit's crypto core, moved to its own repo — AIEphemeral — and is no longer built
# here.)
RUN mkdir -p src/BlazorDX.Interop/wwwroot/dx \
 && cargo build --release --target wasm32-unknown-unknown \
      --manifest-path src/BlazorDX.Compute.Rust/Cargo.toml \
 && cp src/BlazorDX.Compute.Rust/target/wasm32-unknown-unknown/release/dx_grid.wasm \
       src/BlazorDX.Interop/wwwroot/dx/dx_grid.wasm
RUN cd src/BlazorDX.Interop.Ts && npm ci && node build.mjs

# Publish the server host + WASM client, reusing the bundles built above (skip the
# graceful-degrade targets so a missing toolchain can't silently drop the assets).
RUN dotnet publish samples/BlazorDX.Demo/BlazorDX.Demo/BlazorDX.Demo.csproj \
      -c Release -o /app/publish -p:UseAppHost=false \
      -p:SkipTypeScriptBuild=true -p:SkipRustBuild=true

# Gate: the interop assets must be in the publish output. If not, print where they actually
# landed (so the failure is diagnosable) and fail — a broken image must never ship.
RUN if [ ! -f /app/publish/wwwroot/_content/BlazorDX.Interop/dx/grid-interop.js ] \
    || [ ! -f /app/publish/wwwroot/_content/BlazorDX.Interop/dx/dx_grid.wasm ]; then \
      echo '=== interop assets actually present in publish: ==='; \
      find /app/publish/wwwroot -iname 'grid-interop.js' -o -iname 'dx_grid.wasm' -o -iname 'grid-dom.js'; \
      echo '=== _content tree (depth 3): ==='; \
      find /app/publish/wwwroot/_content -maxdepth 3 2>/dev/null | head -60; \
      echo 'ERROR: BlazorDX.Interop static assets missing from expected publish path'; exit 1; \
    fi

# ---- Runtime stage ----------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:aac50ceef10391e78a899e3d2ccd00bbafa2dcb56ccf4586cbccf00edb84fc21 AS runtime

# curl is only for the container HEALTHCHECK. The .NET 10 base image already ships a
# non-root `app` user, so we reuse it rather than creating one.
RUN apt-get update \
 && apt-get install -y --no-install-recommends curl \
 && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build --chown=app:app /app/publish ./
RUN mkdir -p /keys && chown app:app /keys
USER app

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    UseForwardedHeaders=true \
    DOTNET_EnableDiagnostics=0 \
    DataProtection__KeysPath=/keys

# /keys holds the ASP.NET Core DataProtection key ring (antiforgery tokens, auth cookies).
# Mount a persistent volume here in production — without one, every container recreation
# (restart, redeploy) generates a fresh key ring and invalidates every outstanding browser
# session's antiforgery token, breaking in-flight form submissions with
# AntiforgeryValidationException. A bare `docker run` without `-v` still gets a *new* anonymous
# volume each time (same problem); reuse a named volume or bind mount across deployments.
VOLUME ["/keys"]

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=40s --retries=3 \
  CMD curl -fsS http://127.0.0.1:8080/ >/dev/null || exit 1

ENTRYPOINT ["dotnet", "BlazorDX.Demo.dll"]
