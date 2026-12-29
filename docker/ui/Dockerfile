# syntax=docker/dockerfile:1
# Build from the repository root: docker build -f docker/ui/Dockerfile .

FROM node:22-alpine AS build
ENV NG_CLI_ANALYTICS=false
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY shared/ /src/shared/
COPY frontend/ ./
RUN npm run build

FROM nginxinc/nginx-unprivileged:stable-alpine AS runtime
# Address or CIDR of the HTTPS proxy in front of this container, if any.
ENV TRUSTED_PROXY=127.0.0.1 \
    BACKEND_HOST=backend \
    BACKEND_PORT=8080 \
    NGINX_ENVSUBST_FILTER="^(TRUSTED_PROXY|BACKEND_HOST|BACKEND_PORT)$"
COPY docker/ui/security-headers.conf docker/ui/proxy.conf /etc/nginx/snippets/
COPY docker/ui/default.conf.template /etc/nginx/templates/default.conf.template
USER root
RUN rm -rf /usr/share/nginx/html/* /etc/nginx/conf.d/default.conf
USER 101
COPY --from=build /src/frontend/dist/dynares-web/browser/ /usr/share/nginx/html/
EXPOSE 8080
