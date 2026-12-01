import type { RouteRecordRaw } from "vue-router";
export default [
  {
    path: "/skills",
    component: () => import("@layouts/Blank.vue"),
    children: [
      {
        path: "",
        name: "skills",
        component: () => import("@/views/skills/index.vue"),
      },
    ],
  },
] as RouteRecordRaw[];
