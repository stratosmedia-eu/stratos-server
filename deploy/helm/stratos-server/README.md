<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Stratos Media Server Helm chart

This chart deploys the Stratos Media Server with persistent `/config` and `/cache` volumes. The first-run wizard is served by the server on the HTTP port.

The chart intentionally has no default image repository or tag. Set both to an image that exists in your registry. The Stratos server image is published as part of REL-10; OCI chart publishing and the kind-cluster acceptance check remain for that release work.

```sh
helm install stratos ./deploy/helm/stratos-server \
  --set image.repository="$STRATOS_IMAGE_REPOSITORY" \
  --set image.tag="$STRATOS_IMAGE_TAG"
```

The service exposes the Stratos API and admin UI on port 8790 and the Jellyfin-compatible API on port 8096 by default. Set `service.httpPort` and `service.jellyfinPort` to change the service and container ports together.

`persistence.config` stores the server identity, database, settings and logs. `persistence.cache` stores transcodes and resized images. Both use dynamically provisioned persistent volume claims by default; set each `enabled` to `false` only when ephemeral storage is intended. A storage class can be selected with `storageClassName`.

Set non-secret server configuration under `settings` in a values file. For secret values such as a PostgreSQL connection string, add a Kubernetes Secret and reference it under `extraEnvFrom`, for example:

```yaml
extraEnvFrom:
  - secretRef:
      name: stratos-database
```

The chart does not enable test switches by default. The UDP discovery port is not exposed by the ClusterIP service; configure client addresses directly or provide a cluster-specific discovery/networking setup.
