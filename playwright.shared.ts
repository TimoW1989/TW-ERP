// Gemeinsamer Teil von playwright.config.ts und playwright.visual.config.ts: der .NET-Host als webServer.
// Erwartet die gebaute Oberfläche in src/Host/TwErp.Host/wwwroot (npm run build). dotnet kommt aus dem PATH.
export const BASE_URL = 'http://localhost:5080'

export const webServer = {
  command: 'dotnet run --project src/Host/TwErp.Host --no-launch-profile',
  url: `${BASE_URL}/health`,
  reuseExistingServer: !process.env.CI,
  timeout: 180_000,
  stdout: 'ignore' as const,
  stderr: 'pipe' as const,
  env: {
    ASPNETCORE_URLS: BASE_URL,
    ASPNETCORE_ENVIRONMENT: 'Development',
    DOTNET_CLI_TELEMETRY_OPTOUT: '1',
  },
}

export const viewport = { width: 1707, height: 960 }
