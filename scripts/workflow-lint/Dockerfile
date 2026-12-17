FROM kjanat/actionlint:1.17.1@sha256:c0a63b3e5c974c2466ead39404b70e448176beaff8c5ec7af0b2e96191aea661 AS binaries
FROM golang:1.27.4-alpine@sha256:70bd7ddea8b6cbe5d6943cde279d6b67feb10cc924fb9100d1d8757c1575b280 AS builder
# The released binary embeds Go 1.27.0, which has outstanding OSV advisories.
ADD --checksum=sha256:78def64642f4c85bf32a1a9ffc73b67fd5378a022bb8e3bd918d8fe42282729d https://github.com/kjanat/actionlint/archive/refs/tags/v1.17.0.tar.gz /tmp/source.tar.gz
RUN mkdir /source && tar -xzf /tmp/source.tar.gz -C /source --strip-components=1
WORKDIR /source
RUN CGO_ENABLED=0 GOMEMLIMIT=512MiB GOMAXPROCS=2 go build -p 1 -trimpath -ldflags='-s -w' -o /actionlint ./cmd/actionlint
FROM python:3.16.0a2-alpine@sha256:4a34538d009100dc5dc7dad043c3d7f443b7e5e5e3c0afe5d2672c7740476846
# Apply Alpine security updates to the OpenSSL libraries in the pinned base image.
RUN apk upgrade --no-cache libcrypto3 libssl3
COPY --from=builder /actionlint /usr/local/bin/actionlint
COPY --from=binaries /usr/local/bin/shellcheck /usr/local/bin/shellcheck
COPY scripts/requirements.lock.txt /tmp/requirements.lock.txt
RUN pip install --no-cache-dir --upgrade --constraint /tmp/requirements.lock.txt pip pyflakes
WORKDIR /work
ENTRYPOINT ["actionlint"]
