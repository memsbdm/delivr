import { defineConfig } from "oxfmt";

export default defineConfig({
  printWidth: 100,
  associations: [
    {
      files: ["src/**/*.html"],
      language: "angular-html",
    },
  ],
});
