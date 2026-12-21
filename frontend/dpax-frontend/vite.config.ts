import { once } from "node:events"
import { createConnection } from "node:net"
import { resolve } from "node:path"
import tailwindcss from "@tailwindcss/vite"
import react from "@vitejs/plugin-react"
import { defineConfig, type HttpProxy, type Plugin } from "vite"

const httpsApi = new URL("https://localhost:7181")
const apiRoute = "^/api(?:/|\\?|$)"
let apiProxy: HttpProxy.ProxyServer

async function isHttpsApiListening() {
  const socket = createConnection({
    host: httpsApi.hostname,
    port: Number(httpsApi.port),
    signal: AbortSignal.timeout(250),
  })

  try {
    await once(socket, "connect")
    return true
  } catch {
    return false
  } finally {
    socket.destroy()
  }
}

const preferHttpsApi: Plugin = {
  name: "dpax-https-api-proxy",
  configureServer(server) {
    server.middlewares.use(async (request, response, next) => {
      if (!request.url?.match(apiRoute) || !(await isHttpsApiListening())) {
        return next()
      }

      // The local HTTPS launch profile uses an ASP.NET Core development certificate.
      apiProxy.web(request, response, { target: httpsApi.href, secure: false })
    })
  },
}

// https://vite.dev/config/
export default defineConfig({
  plugins: [react(), tailwindcss(), preferHttpsApi],
  resolve: {
    alias: {
      "@": resolve(import.meta.dirname, "./src"),
    },
  },
  server: {
    proxy: {
      [apiRoute]: {
        target: "http://localhost:5195",
        changeOrigin: true,
        configure(proxy) {
          apiProxy = proxy
        },
      },
    },
  },
})
