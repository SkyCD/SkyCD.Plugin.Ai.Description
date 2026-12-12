using System.Collections.Generic;

namespace SkyCD.Plugin.Ai.Description.Models;

internal sealed record AcpConnectionCheck(bool SessionOpened, IReadOnlyList<AcpAuthenticationMethod> Methods, bool CanLogout = false, string? AuthState = null);
