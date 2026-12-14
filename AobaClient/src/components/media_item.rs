use dioxus::prelude::*;

use crate::{
	components::{Toolbar, icons::Stack},
	contexts::init_thumb_loader,
	route::Route,
	rpc::aoba::{MediaClass, MediaModel, MediaType, ThumbData},
};
pub type OnItemSelectedEvent = (String, bool);

pub struct MediaClassChangeEvent {
	pub id: String,
	pub class: MediaClass,
}

#[derive(PartialEq, Clone, Props)]
pub struct MediaItemProps {
	pub item: MediaModel,
	pub is_selected: bool,
	pub on_class_changed: EventHandler<MediaClassChangeEvent>,
	pub on_deleted: EventHandler<String>,
	pub on_selected: EventHandler<OnItemSelectedEvent>,
	pub bulk_change_class: EventHandler<MediaClass>,
}

const MEDIA_ITEM_CSS: Asset = asset!("/assets/style/mediaItem.scss");

#[component]
pub fn MediaItem(props: MediaItemProps) -> Element {
	let item = props.item;
	let media_type = item.media_type();
	let class = item.class();
	let class_string = class.to_class_name();
	let thumb = item.thumb.expect("This should never happen");
	let id = item.id.unwrap_or_default().value;
	let dims = item
		.dimensions
		.map(|d| format!("{}x{}", d.width, d.height))
		.unwrap_or_default();
	let media_url = item.media_url.clone();
	let selected_class = match props.is_selected {
		true => "selected",
		false => "",
	};
	let thumb_data = init_thumb_loader(id.clone(), thumb, item.main_thumb_pending);

	rsx! {
		div {
			"data-id" : id.clone(),
			class: "mediaItem {class_string} {selected_class}",
			Toolbar {
				id: id.clone(), media_url, media_class: class, selected: props.is_selected,
				on_deleted: props.on_deleted, on_class_change: props.on_class_changed,
				on_selected: props.on_selected
			}
			Link {
				to: Route::Media { id: id.clone() },
				class: "content",
				MediaThumb { media_type, data: thumb_data.cloned(), autoplay: class != MediaClass::Nsfw }
			}
			div {
				class: "info",
				div {
					class: "title",
					{item.filename}
				}
				div {
					class: "type",
					"{media_type}"
				}
				div  {
					class: "meta",
					{dims}
				}
			}
		}
		document::Link {href: MEDIA_ITEM_CSS, rel: "stylesheet" }
	}
}

#[component]
fn MediaThumb(media_type: MediaType, data: ThumbData, autoplay: bool) -> Element {
	let size = data.size.unwrap();
	match data.data.unwrap() {
		crate::rpc::aoba::thumb_data::Data::Video(video) => rsx! {
			video {
				src: video.url,
				autoplay,
				muted: true,
				playsinline: true,
				draggable: false,
				height: size.height,
				width: size.width,
				loop: true
			}
		},
		crate::rpc::aoba::thumb_data::Data::Image(image) => rsx! {
			img {
				src: image.url,
				draggable: false,
				height: size.height,
				width: size.width,
				loading: "lazy"
			}
		},
		crate::rpc::aoba::thumb_data::Data::Icon(_) => rsx! { Stack{} },
		crate::rpc::aoba::thumb_data::Data::Status(_) => rsx! {
			div{
				style: "height: {size.height}px; width: {size.width}px;",
				class: "loading",
			}
		},
	}
}

#[component]
pub fn MediaItemPlaceHolder() -> Element {
	return rsx! {
		div { class: "mediaItem placeholder",
			img { },
			span { class: "info",
				span { class: "name" }
				span { class: "details",
					span { }
					span { }
				}
			}
		}
	};
}
