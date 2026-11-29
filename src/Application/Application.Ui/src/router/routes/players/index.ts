import type { RouteRecordRaw } from "vue-router";
export default [
  {
    path: "/players",
    component: () => import("@layouts/Blank.vue"),
    children: [
      {
        path: "",
        name: "players",
        component: () => import("@/views/players/index.vue"),
      },
      {
        path: ":key",
        name: "player",
        component: () => import("@/views/players/player.vue"),
      },
    ],
  },
] as RouteRecordRaw[];
