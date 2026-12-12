# Agent Description Generation

Install **Agent Description Generation** from the SkyCD Marketplace.

The first PyPI agent installation needs internet access. SkyCD looks up the latest stable uv release,
verifies the selected archive, and lets uv provision Python inside the plugin’s storage.
SkyCD reuses the downloaded runtime for later PyPI agent installs.

In SkyCD, open **Options → ACP agents** and click **Login** on an installed agent.
If the agent needs sign-in, choose a supported method and click **Sign in**.
For Google Antigravity, **Continue with Google** opens the agent’s browser sign-in.
SkyCD checks that the agent can start a session. Use **Use** and **Save** to make it your active agent.

Build with .NET 10 and SkyCD `main` checked out at .host/SkyCD. Run dotnet test -c Release.
