import { origin } from "@origin/ci";

origin({
  on: { pull_request: true, push: { branches: ["main"] } },
  jobs: {
    backend: {
      name: "Backend build and tests",
      inputs: ["backend/**", "shared/**"],
      workingDirectory: "backend",
      timeout: "15m",
      env: {
        DOTNET_ROOT: "/tmp/dotnet",
        DOTNET_CLI_TELEMETRY_OPTOUT: "1",
        DOTNET_NOLOGO: "1",
      },
      steps: [
        [
          "curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh",
          "bash /tmp/dotnet-install.sh --channel 10.0 --install-dir /tmp/dotnet",
          'echo /tmp/dotnet >> "$ORIGIN_CI_PATH"',
        ].join("\n"),
        "dotnet restore DynaRes.slnx",
        'out="$(dotnet list DynaRes.slnx package --vulnerable --include-transitive)" && echo "$out" && ! echo "$out" | grep -q "has the following vulnerable"',
        "dotnet build DynaRes.slnx --no-restore -c Release",
        "dotnet test DynaRes.slnx --no-build -c Release",
        {
          // Checks that the model matches the latest migration without needing a database.
          run: [
            "dotnet tool restore",
            "dotnet ef migrations has-pending-model-changes --project src/DynaRes.Infrastructure --startup-project src/DynaRes.Api --configuration Release --no-build",
          ].join("\n"),
          env: {
            ConnectionStrings__Default: "Server=localhost;Database=dynares;User=ci",
            Auth__SigningKey: "ci-only-placeholder-signing-key-not-a-secret",
            Auth__FrontendBaseUrl: "http://localhost:4200",
            Email__Provider: "File",
          },
        },
      ],
    },
    scripts: {
      name: "Secret and script checks",
      inputs: ["**"],
      timeout: "5m",
      steps: ["bash scripts/check-secrets.sh", 'for f in scripts/db/*.sh; do bash -n "$f" || exit 1; done'],
    },
    frontend: {
      name: "Frontend build and tests",
      inputs: ["frontend/**", "shared/**"],
      workingDirectory: "frontend",
      timeout: "15m",
      env: { NG_CLI_ANALYTICS: "false" },
      steps: [
        "npm ci",
        "npm audit --audit-level=high",
        "node scripts/check-security.mjs",
        "npm run build:staging",
        "npm run build",
        "npx ng test --watch=false",
      ],
    },
  },
});
