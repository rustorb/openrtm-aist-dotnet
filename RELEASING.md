# Releasing

The package `OpenRTM.Aist` is pushed to nuget.org by
`.github/workflows/release.yml` with trusted publishing: no API key is stored
in the repository.

## Once, before the first release

1. On nuget.org, open *Trusted Publishing* (account menu) and add a policy:
   - repository owner: `rustorb`, repository: `openrtm-aist-dotnet`
   - workflow file: `release.yml`
   - environment: `release`
2. In this repository's *Settings → Environments*, create the environment
   `release` and add the secret `NUGET_USER`: the nuget.org user name (not
   the e-mail) that owns the policy.

The package does not include librtmc: install OpenRTM-aist 2.x and librtmc
(prebuilt on the [librtmc releases](https://github.com/rustorb/openrtm-aist-c/releases)),
as the README says.

## Each release

1. Set `<Version>` in `src/OpenRTM.Aist/OpenRTM.Aist.csproj` and merge to `main`.
2. Publish a GitHub Release with tag `vX.Y.Z` on `main`.
   The workflow packs the package, checks that the tag matches the version,
   pushes it to nuget.org and attaches it to the release.
