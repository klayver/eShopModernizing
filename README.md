# eShopModernizing – Legacy-Baseline

Fork von [dotnet-architecture/eShopModernizing](https://github.com/dotnet-architecture/eShopModernizing) (MIT, Stand 25.10.2023), reduziert auf die Legacy-Anwendungen.
Ausgangsstand für einen Vergleich agentischer Modernisierungswerkzeuge (Claude Code vs. GitHub Copilot Modernization / Azure Catalyst).

Entfernt wurden alle bereits portierten oder modernisierten Varianten, Deployment-Artefakte und die zugehörige Dokumentation, damit beide Werkzeuge vom selben Stand ohne Lösungsvorlagen starten.

## Inhalt

| Ordner | Inhalt |
|---|---|
| `eShopLegacyMVCSolution/` | Backoffice für den Produktkatalog, ASP.NET MVC 5 + Web API 2 |
| `eShopLegacyNTier/` | WCF-Service und WinForms-Client für den Produktkatalog |
| `eShopLegacyWebFormsSolution/` | Dasselbe Backoffice als ASP.NET Web Forms |

## Voraussetzungen

Windows mit Visual Studio und dem Workload für ASP.NET- und Webentwicklung, .NET Framework 4.x Developer Packs, SQL Server LocalDB.
Die Apps laufen ohne Datenbank, wenn in der `Web.config` `UseMockData` auf `true` steht (gilt für MVC und Web Forms).

## Lizenz

MIT, siehe [LICENSE](LICENSE).
