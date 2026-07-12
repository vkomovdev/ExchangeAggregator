FROM node:22-alpine AS build
WORKDIR /app
COPY frontend/dashboard/package*.json ./
RUN npm ci
COPY frontend/dashboard/ ./
RUN npm run build

FROM nginx:alpine AS runtime
COPY --from=build /app/dist /usr/share/nginx/html
COPY frontend/dashboard/nginx.conf /etc/nginx/conf.d/default.conf
EXPOSE 80
