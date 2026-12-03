# Builds, versions and deploys with GitHub Actions

Every commit is built and tested on GitHub. A release, a version tag such as `v1.0.5`, is built and deployed to the home lab
cluster by a runner that lives in the cluster. Nothing about the cluster or the registry is stored in GitHub.

```
commit / pull request ──► CI (GitHub's runners): server tests, site build and tests, deploy script tests

tag v1.0.5 ───────────────► Deploy (runner in the cluster): CI again, build what changed, push, helm upgrade, GitHub release
 ▲
 └── made by hand (git tag) or by the Release workflow (Actions tab > Release > Run workflow)
```

The same tag also builds the site for **itch.io** and uploads it with butler (`.github/workflows/itch.yml`); until the itch.io
secret and target are set, that run only leaves a notice. See [ITCH.md](ITCH.md).

## Versions

Versions are `MAJOR.MINOR.PATCH`, from git tags `vMAJOR.MINOR.PATCH`.

- **Patch** goes up for every ordinary release: `1.0.4` to `1.0.5`. This is the default of the Release workflow.
- **Minor** for something new, **major** for a break: choose it when you run the Release workflow, or tag it yourself.
- Tags that are not of that exact form (`v0.0.1-beta1`, `nightly`) are ignored when the next number is worked out.

What a version gives you:

- A git tag and a GitHub release with generated notes.
- Each image in the registry is tagged `v1.0.5` and `latest`, next to its build tag (`snake-ui:v1.0.5`, `snake-ui:latest` and `snake-ui:src-3f558ee10481`).
  This is the same when you run `deploy.sh` by hand: without a `VERSION` it works out the next one by itself (see below).
- The Deployments carry the label `app.kubernetes.io/version: v1.0.5` (`kubectl -n home-apps get deploy -L app.kubernetes.io/version`).
- Pods run the **source** tag, so a release that did not change an image does not restart it. A release that only touches
  the site does not drop the players from the game server.

**Running `deploy.sh` by hand** needs no version: a run that builds something is a new release, and the script takes the next patch after the
highest `vX.Y.Z` among the git tags and, with podman (which can list a registry's tags), the tags of the registry, so a local deploy never reuses a number; the
first is `v1.0.0`. A run that builds nothing makes no version. `VERSION=1.0.9` (or `v1.0.9`) sets it; a fixed `TAG` does not get one. The script does not
create the git tag: to mark the commit run `git tag -a v1.0.9 -m "Release 1.0.9"` (and push it to have CI release it).

Release from `main`: run **Release** in the Actions tab (it refuses other branches). Or tag by hand; the deploy starts by itself:

```bash
git tag v1.0.5
git push origin v1.0.5
```

**Rollback:** run **Deploy** in the Actions tab with the version to go back to (for example `1.0.4`). It checks out that tag and
deploys it; images that exist are not rebuilt.

## One-time setup

### 1. The runner in the cluster

The runner is a scale set of the lab's [Actions Runner Controller](https://github.com/actions/actions-runner-controller), which
already runs in the namespace `devops` with the other projects' runners (controller `arc`, chart 0.12.1). Its source of truth is the
home-lab repository (`helms/home-lab/main`): `helmfile.devops.yaml.gotmpl` and the SOPS file `secrets/devops-encrypted.yaml`. It starts
a pod when a deploy begins and removes it afterwards; each pod has its own Docker daemon (`dind`) to build the images.

1. What the runner may do in the cluster: only home-apps and infrastructure (`deploy/homelab/ci/runner/rbac.yaml`, ServiceAccount
   `snake-deploy-runner` in `devops`):

   ```bash
   kubectl apply -f deploy/homelab/ci/runner/rbac.yaml
   ```

2. A token that lets the controller register runners in this repository: a fine-grained personal access token for
   `dev-vinicius-andrade/snake-game` with **Administration: read and write** (Metadata read comes with it), or a classic one with the
   `repo` scope.

3. The entry in the lab's runner config, added with `sops secrets/devops-encrypted.yaml` in the home-lab repository (only the token
   is encrypted):

   ```yaml
   - name: snake-game
     token: <the token>
     url: https://github.com/dev-vinicius-andrade/snake-game
     label: snake-deploy                       # the label the workflow asks for: runs-on: snake-deploy
     maxRunners: 1                             # deploys must not overlap
     serviceAccountName: snake-deploy-runner
   ```

4. Apply it from the home-lab repository: `./bootstrap.sh devops` (decrypts the config to a temporary file and runs
   `helmfile -f helmfile.devops.yaml.gotmpl sync`).

`kubectl -n devops get autoscalingrunnerset snake-game` shows it, and the repository's Settings > Actions > Runners lists `snake-deploy`.

### 2. In the repository (Settings)

- **Actions > General > Workflow permissions:** *Read and write permissions* (the Release workflow pushes the tag and creates the release).
- **Secrets and variables > Actions > Variables** (optional, these are the defaults):
  `REGISTRY` = `cr.homel4b.dev/home-apps`, `PUBLIC_HOST` = `snake.web.games.andradev.io`.
- No registry password and no kubeconfig are needed: the deploy reads the image pull Secret `cr-homel4b` from the cluster to
  log in, and talks to the cluster as the runner's own service account.

That Secret's robot account must be allowed to **push**, not only pull, to the registry project.

### 3. Old image workflows (removed)

Three workflows, `docker-build-and-push-*.yml`, used to start on `v*` tags and push images to another registry with the
`CODESCOVERY_*` secrets. That registry is gone (its certificate no longer answers for its name), so they failed on every tag,
and they were removed on 2026-12-02. The images of a release are built by the deploy script. The `CODESCOVERY_*` secrets of
the repository are no longer read by anything and can be deleted.

## How a deploy works

`deploy/homelab/deploy.sh`, the same script you can run by hand, with `KUBE_CONTEXT=in-cluster` (no kubeconfig: the pod's service
account), `CONTAINER_TOOL=docker` and `VERSION=<version>`. It builds the images whose sources changed, pushes them, tags the
deployed images with the version, and upgrades the three Helm releases. Secrets are never recreated: the script keeps the ones
that exist.

The scripts have tests that run without a cluster, in CI and by hand:

```bash
bash deploy/homelab/ci/deploy.test.sh
bash deploy/homelab/ci/next-version.test.sh
```

## When something goes wrong

- **The deploy job waits and never starts:** no runner is registered. `kubectl -n devops logs deploy/arc-gha-rs-controller`
  usually says why (a wrong secret or missing app permission).
- **`forbidden` from kubectl in the deploy:** the runner's service account lacks a right. See `rbac.yaml`.
- **The push is refused:** the robot account in `cr-homel4b` can only pull.
- **A deploy was interrupted:** run it again; builds and Helm upgrades are safe to repeat.
