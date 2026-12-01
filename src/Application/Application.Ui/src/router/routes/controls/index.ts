import type { RouteRecordRaw } from "vue-router";
export default [
  {
    path: "/controls",
    component: () => import("@layouts/Blank.vue"),
    children: [
      {
        path: "",
        name: "controls",
        component: () => import("@/views/controls/index.vue"),
      },
    ],
  },
] as RouteRecordRaw[];
