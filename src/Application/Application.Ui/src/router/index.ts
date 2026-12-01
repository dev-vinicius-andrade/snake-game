import { createRouter, createWebHashHistory, createWebHistory } from "vue-router";
import { useImportRoutes } from "@/composables/useImportRoutes";
import { resolveBuildTarget } from "@/config/buildTarget";
const routes = useImportRoutes(
  import.meta.glob("@/router/routes/**/*.*s", { eager: true })
);
// The site uses the address itself; the itch build keeps the route after `#`, because itch serves one file and no other path.
const router = createRouter({
  history: resolveBuildTarget().history === "hash" ? createWebHashHistory() : createWebHistory(process.env.BASE_URL),
  routes,
});

export default router;
