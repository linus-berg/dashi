using Dashi.Api.Catalog;
using Dashi.Api.Configuration;
using Dashi.Api.Health;

namespace Dashi.Api.Json;

/// <summary>Builds the public API documents from the catalog and the health states.</summary>
public static class CatalogMapper {
  public static CatalogResponse ToResponse(PortalCatalog catalog,
                                           ProbeOptions probe) {
    return new CatalogResponse {
      Title = catalog.Title,
      Version = DashiVersion.S_CURRENT,
      Revision = catalog.Revision,
      LoadedAt = catalog.LoadedAt,
      Notice = catalog.Notice == null
                 ? null
                 : new NoticeModel(
                   catalog.Notice.Level switch {
                     NoticeLevel.WARNING => NoticeLevelModel.WARNING,
                     NoticeLevel.DANGER => NoticeLevelModel.DANGER,
                     _ => NoticeLevelModel.INFO
                   },
                   catalog.Notice.Text
                 ),
      Categories = catalog.Categories,
      Request = catalog.Request?.AbsoluteUri,
      Probe = new ProbeModel(probe.IntervalSeconds, probe.TimeoutSeconds),
      Services = catalog.Services.Select(
                          s => new ServiceModel {
                            Id = s.Id,
                            Title = s.Title,
                            Url = s.Url.AbsoluteUri,
                            Health = s.HealthUrl?.AbsoluteUri,
                            Docs = s.Docs?.AbsoluteUri,
                            Icon = Icon(s.Icon),
                            Description = s.Description,
                            Protocol = s.Protocol
                          }
                        )
                        .ToList(),
      Ecosystems = catalog.Ecosystems.Select(
                            e => new EcosystemModel {
                              Id = e.Id,
                              Title = e.Title,
                              Category = e.Category,
                              Icon = Icon(e.Icon),
                              Service = e.ServiceId,
                              Description = e.Description,
                              Clients = e.Clients,
                              Setup = e.Setup.Select(
                                         s => new SetupModel(
                                           s.Label,
                                           s.Code,
                                           s.Note
                                         )
                                       )
                                       .ToList(),
                              Notes = e.Notes,
                              Limitations = e.Limitations,
                              Request =
                                (e.Request ?? catalog.Request)?.AbsoluteUri,
                              Docs = e.Docs?.AbsoluteUri
                            }
                          )
                          .ToList(),
      Domains = catalog.Domains.Select(
                         d => new DomainModel {
                           Id = d.Id,
                           Host = d.Host,
                           Path = d.Path,
                           Wildcard = d.IsWildcard,
                           Ecosystem = d.EcosystemId,
                           Service = d.ServiceId,
                           Note = d.Note,
                           Probe = d.ProbeUrl?.AbsoluteUri
                         }
                       )
                       .ToList(),
      Links = catalog.Links.Select(
                       l => new LinkModel {
                         Id = l.Id,
                         Title = l.Title,
                         Url = l.Url.AbsoluteUri,
                         Category = l.Category,
                         Description = l.Description,
                         Icon = Icon(l.Icon),
                         Health = l.HealthUrl != null,
                         Featured = l.Featured,
                         Keywords = l.Keywords
                       }
                     )
                     .ToList(),
      Ca = catalog.Cas.Select(
                    c => new CaModel {
                      Name = c.Name,
                      Title = c.Title,
                      Description = c.Description,
                      Url = $"/ca/{c.Name}.crt",
                      FileName = $"{c.Name}.crt",
                      Certificates = c.Certificates.Select(
                                        x => new CertificateModel {
                                          Subject = x.Subject,
                                          Issuer = x.Issuer,
                                          Sha256 = x.Sha256,
                                          SerialNumber = x.SerialNumber,
                                          NotBefore = x.NotBefore,
                                          NotAfter = x.NotAfter,
                                          IsCa = x.IsCertificateAuthority,
                                          SelfSigned = x.IsSelfSigned
                                        }
                                      )
                                      .ToList()
                    }
                  )
                  .ToList()
    };
  }

  public static StatusResponse ToStatus(CatalogStore store,
                                        HealthMonitor monitor,
                                        DateTimeOffset now) {
    PortalCatalog catalog = store.Current;
    LoadState? state = store.State;
    Dictionary<string, TargetStatus> services = new(StringComparer.Ordinal);
    Dictionary<string, TargetStatus> links = new(StringComparer.Ordinal);
    Dictionary<string, TargetStatus> domains = new(StringComparer.Ordinal);
    foreach (TargetHealth health in monitor.States.Values) {
      TargetStatus status = new() {
        State = health.State,
        Url = health.Url.AbsoluteUri,
        LatencyMs = health.LatencyMs,
        Error = health.Error,
        StatusCode = health.StatusCode,
        CheckedAt = health.CheckedAt,
        ChangedAt = health.ChangedAt
      };
      Dictionary<string, TargetStatus> target = health.Kind switch {
        TargetKind.SERVICE => services,
        TargetKind.LINK => links,
        _ => domains
      };
      target[health.Id] = status;
    }

    return new StatusResponse {
      GeneratedAt = now,
      IntervalSeconds = monitor.Interval.TotalSeconds,
      LastRound = monitor.LastRound,
      Config = new ConfigStatus {
        Path = store.Loader.ConfigPath,
        Valid = state?.Success ?? true,
        AttemptedAt = state?.AttemptedAt ?? catalog.LoadedAt,
        Revision = catalog.Revision,
        LoadedAt = catalog.LoadedAt,
        Problems = (state?.Problems ?? [])
                   .Select(
                     p => new ProblemModel(p.Path, p.Line, p.Column, p.Message)
                   )
                   .ToList()
      },
      Services = services,
      Links = links,
      Domains = domains
    };
  }

  private static IconModel? Icon(IconRef? icon) {
    if (icon == null) {
      return null;
    }

    return icon.Blueprint != null
             ? new IconModel(icon.Blueprint, null)
             : new IconModel(
               null,
               $"/icons/{Uri.EscapeDataString(icon.File!)}"
             );
  }
}