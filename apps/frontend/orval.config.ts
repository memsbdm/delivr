import { defineConfig } from "orval";

export default defineConfig({
  delivr: {
    input: {
      target: "./openapi/Delivr.Api.json",
    },
    output: {
      target: "./src/app/api/generated/delivr.ts",
      client: "angular-query",
      httpClient: "angular",
      clean: true,
    },
  },
});
