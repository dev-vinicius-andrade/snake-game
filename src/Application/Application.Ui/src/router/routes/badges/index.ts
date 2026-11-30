import type { RouteRecordRaw } from "vue-router";
export default [
  {
    path: "/badges",
    component: () => import("@layouts/Blank.vue"),
    children: [
      {
        path: "",
        name: "badges",
        component: () => import("@/views/badges/index.vue"),
      },
    ],
  },
] as RouteRecordRaw[];
