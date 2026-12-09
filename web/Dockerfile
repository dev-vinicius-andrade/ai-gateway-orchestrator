# Build stage: compile the React manager UI into static files.
FROM node:22-alpine AS build
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci

COPY . .
RUN npm run build

# Runtime stage: nginx serves the SPA and proxies /api to the API service,
# injecting the X-Api-Key header so the browser never holds the key.
FROM nginx:alpine AS runtime

# Only GATEWAY_API_KEY and the runtime DNS resolver are substituted into the template;
# nginx variables such as $uri and $host are left untouched by envsubst.
# NGINX_ENTRYPOINT_LOCAL_RESOLVERS makes the image export NGINX_LOCAL_RESOLVERS from
# /etc/resolv.conf, so the proxy works under Docker and Podman alike.
ENV NGINX_ENTRYPOINT_LOCAL_RESOLVERS=1
ENV NGINX_ENVSUBST_FILTER=^(GATEWAY_API_KEY|NGINX_LOCAL_RESOLVERS)$

COPY nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY --from=build /app/dist /usr/share/nginx/html

EXPOSE 80
