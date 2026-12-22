# syntax=docker/dockerfile:1

# The base images are pinned by digest (the tag says what they are, the digest what they were when a release was built); Dependabot moves both.
# Tag and digest together are on purpose, an exception to SonarQube's docker:S8431 stated in ci.yml and ADR 0013: do not "fix" it.

# The build stages run on the builder's own architecture (their output does not depend on the target one): only the last stage is
# per architecture, and it only copies files, so a multi-architecture image is built without emulation.
# The constraint that comes with it: an asset that differs per architecture (a native library) must be chosen with ARG TARGETARCH
# (or `dotnet publish -a`), never by the architecture of the builder, or the arm64 image gets amd64 files and fails only when it runs.
FROM --platform=$BUILDPLATFORM node:26-alpine@sha256:5f34ae846dc28d3666d2929d94301a3cf79ca946c36f467525ee869dfb171e33 AS frontend
WORKDIR /build
COPY package.json yarn.lock ./
# Node 26 images no longer ship corepack: it is installed first, to get the Yarn 1 of package.json.
RUN npm install -g corepack && corepack enable && yarn install --frozen-lockfile
COPY frontend ./frontend
RUN yarn build

# The search by meaning (ADR 0034): the vector library for the target architecture and the model, each fetched at a pinned version and verified by checksum.
FROM --platform=$BUILDPLATFORM node:26-alpine@sha256:5f34ae846dc28d3666d2929d94301a3cf79ca946c36f467525ee869dfb171e33 AS native
RUN apk add --no-cache bash curl
COPY tools/native /tools/native
# The model is the same for every architecture and the largest download: it comes before the architecture, so that a multi-architecture build has one layer of it.
RUN /tools/native/fetch-model.sh /out/models/granite-embedding-97m-multilingual-r2
ARG TARGETARCH
RUN case "${TARGETARCH}" in \
      amd64) system=linux-x86_64 ;; \
      arm64) system=linux-aarch64 ;; \
      *) echo "unsupported architecture ${TARGETARCH}" >&2; exit 1 ;; \
    esac \
    && /tools/native/fetch-vector-library.sh "$system" /out/sqlite-vec

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0@sha256:de4fe90a98845d75910b9769662465c84de1a934665c431279d1382b2bddc02b AS backend
ARG VERSION=0.0.0-dev
WORKDIR /build
COPY global.json Directory.Build.props Directory.Packages.props ./
# The projects that ship, copied alone first so that packages are restored in a layer a source change does not invalidate.
COPY src/Mnemarr.Host/Mnemarr.Host.csproj src/Mnemarr.Host/
COPY src/Mnemarr.Api.V1/Mnemarr.Api.V1.csproj src/Mnemarr.Api.V1/
COPY src/Mnemarr.Core/Mnemarr.Core.csproj src/Mnemarr.Core/
RUN dotnet restore src/Mnemarr.Host/Mnemarr.Host.csproj
COPY src ./src
RUN dotnet publish src/Mnemarr.Host/Mnemarr.Host.csproj -c Release --no-restore -o /app -p:Version=${VERSION} \
    && mkdir /config

# Chiseled image: no shell, no package manager, non-root user by default.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled@sha256:2721816bf06e13da5a162a9e3ee759ae475697f75730e25cca647976034896e0
WORKDIR /app
COPY --from=backend /app ./
COPY --from=frontend /build/_output/UI ./wwwroot
# The model and the vector library are part of the image, so that a first start needs no network (ADR 0034). Owned by root and read-only for the application.
COPY --from=native /out/models /models
COPY --from=native /out/sqlite-vec /opt/sqlite-vec
# The programs a machine installs (ADR 0027 §12, ADR 0029): the CI puts here the ones it built and tested for this commit; a build without them
# (a developer's `docker build`) serves none, and the page of the machines then offers no line to run.
# Owned by root and read-only for the application: the programs it serves are not something it can change.
COPY collector-programs /collector-programs
# The chiseled image has no shell to create folders: copy an empty one owned by the app user.
COPY --from=backend --chown=1654:1654 /config /config
ENV MNEMARR__DATAFOLDER=/config
ENV MNEMARR__COLLECTORS__DOWNLOADFOLDER=/collector-programs
ENV MNEMARR__EMBEDDINGS__MODELFOLDER=/models/granite-embedding-97m-multilingual-r2
ENV MNEMARR__EMBEDDINGS__EXTENSIONPATH=/opt/sqlite-vec/vec0.so
# The base image sets ASPNETCORE_HTTP_PORTS=8080, which the Urls setting of appsettings.json overrides with a warning at every start.
ENV ASPNETCORE_HTTP_PORTS=
# The app user of the chiseled image, stated so that nothing reads this image as running as root.
USER 1654:1654
VOLUME /config
EXPOSE 8383
ENTRYPOINT ["dotnet", "Mnemarr.dll"]
