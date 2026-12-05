import { App, DirectiveBinding } from "vue";
import { VNodeRenderer } from "@types";
import { fillParent } from "./fillParent";

export default {
  install: (app: App, _options: any) => {
    app.config.globalProperties.$utils = {
      // Create utils here case needed
    };
    app.directive(
      "background-color",
      (el, binding: DirectiveBinding, _vnode: VNodeRenderer) => {
        el.style.backgroundColor = binding.arg;
      }
    );
    app.directive(
      "fill-height",
      (el, _binding: DirectiveBinding, _vnode: VNodeRenderer) => {
        el.style.height = "100vh";
      }
    );
    app.directive(
      "fill-parent",
      (el, _binding: DirectiveBinding, _vnode: VNodeRenderer) => {
        fillParent(el);
      }
    );
    app.directive(
      "color",
      (el, binding: DirectiveBinding, _vnode: VNodeRenderer) => {
        el.style.color = binding.arg;
      }
    );
    app.directive(
      "width",
      (el, binding: DirectiveBinding, _vnode: VNodeRenderer) => {
        el.style.width = binding.arg;
      }
    );
    app.directive(
      "height",
      (el, binding: DirectiveBinding, _vnode: VNodeRenderer) => {
        el.style.height = binding.arg;
      }
    );
  },
};
