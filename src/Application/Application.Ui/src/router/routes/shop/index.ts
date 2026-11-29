import type { RouteRecordRaw } from "vue-router";
export default [
  {
    path: "/shop",
    component: () => import("@layouts/Blank.vue"),
    children: [
      {
        path: "",
        name: "shop",
        component: () => import("@/views/shop/index.vue"),
      },
    ],
  },
] as RouteRecordRaw[];
